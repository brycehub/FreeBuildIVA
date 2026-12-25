using System.Collections.Generic;
using FreeIva;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// On every part that can work inside a cabin. If it's in one, it stays out of sight: what the player sees is the object in
	// the cabin. It hangs on the cabin without weight or drag of its own, like the game's own small parts.
	public class ModuleCabinDevice : PartModule, IAirstreamShield
	{
		[KSPField(isPersistant = true)]
		public string inside = ""; // which object in the cabin this is, or nothing for an ordinary part

		public bool IsInside { get { return !string.IsNullOrEmpty(inside); } }

		public static ModuleCabinDevice On(Part part) { return part == null ? null : part.FindModuleImplementing<ModuleCabinDevice>(); }

		public static bool IsHidden(Part part)
		{
			ModuleCabinDevice module = On(part);
			return module != null && module.IsInside;
		}

		int moving; // 1 while filling, -1 while emptying
		float lookAgain;

		public void PutInside(string id)
		{
			inside = id;
			Tuck();
		}

		// Before the game sets up its physics
		void Tuck()
		{
			if (part == null || !IsInside) return;
			part.physicalSignificance = Part.PhysicalSignificance.NONE;
			part.PhysicsSignificance = 1;
			Hide();
		}

		void Hide()
		{
			if (part == null) return;
			foreach (Renderer renderer in part.GetComponentsInChildren<Renderer>(true)) if (IsOwn(renderer) && renderer.enabled) renderer.enabled = false;
			foreach (Collider collider in part.GetComponentsInChildren<Collider>(true)) if (IsOwn(collider) && collider.enabled) collider.enabled = false;
			foreach (Light light in part.GetComponentsInChildren<Light>(true)) if (IsOwn(light) && light.enabled) light.enabled = false;
		}

		// Parts hang inside each other's transforms
		bool IsOwn(Component piece) { return piece.GetComponentInParent<Part>() == part; }

		public override void OnLoad(ConfigNode node)
		{
			base.OnLoad(node);
			if (HighLogic.LoadedScene != GameScenes.LOADING) Tuck();
		}

		public override void OnStart(StartState state)
		{
			base.OnStart(state);
			Tuck();
			if (IsInside) part.AddShield(this);
			ShowButtons();
		}

		public override void OnStartFinished(StartState state)
		{
			base.OnStartFinished(state);
			if (IsInside) Hide();
		}

		void ShowButtons()
		{
			bool isTank = IsInside && HighLogic.LoadedSceneIsFlight && Movable().Count > 0;
			Events["Fill"].active = isTank && moving <= 0;
			Events["Empty"].active = isTank && moving >= 0;
			Events["Stop"].active = isTank && moving != 0;
		}

		void Update()
		{
			if (!IsInside) return;
			if (HighLogic.LoadedSceneIsFlight && part.vessel != null && part.parent == null && part.vessel.rootPart == part) { part.Die(); return; } // the cabin is gone, and so is this
			if (Time.unscaledTime < lookAgain) return;
			lookAgain = Time.unscaledTime + 1; // other mods switch pictures on now and then
			Hide();
			if (part.CrewCapacity > 0 && HighLogic.LoadedSceneIsFlight)
			{
				CheckTransfers();
				ShowPeople();
			}
		}

		// ---- the wind doesn't get in here ----

		public bool ClosedAndLocked() { return IsInside; }
		public Vessel GetVessel() { return vessel; }
		public Part GetPart() { return part; }

		// ---- getting in and out, for a freezer ----

		readonly List<BaseEvent> people = new List<BaseEvent>();
		readonly List<ProtoCrewMember> whose = new List<ProtoCrewMember>();
		string known = "";

		// DeepFreeze takes frozen kerbals off the crew list, but they're still in there
		static int Frozen(Part part)
		{
			foreach (PartModule module in part.Modules)
			{
				if (module.moduleName != "DeepFreezer") continue;
				object count = module.Fields["TotalFrozen"] != null ? module.Fields.GetValue("TotalFrozen") : HarmonyLib.Traverse.Create(module).Field("TotalFrozen").GetValue();
				return count is int ? (int)count : 0;
			}
			return 0;
		}

		// Why nobody can take this away, or null
		public static string Occupied(Part part)
		{
			if (part == null) return null;
			if (part.protoModuleCrew.Count > 0) return part.protoModuleCrew[0].name + " is in there";
			return Frozen(part) > 0 ? "Someone is frozen in there, thaw them first" : null;
		}

		// A button for everyone in the cabin, and for whoever is in here
		void ShowPeople()
		{
			Part cabin = part.parent;
			if (cabin == null) return;
			whose.Clear();
			whose.AddRange(part.protoModuleCrew);
			int inHere = whose.Count;
			if (inHere + Frozen(part) < part.CrewCapacity) whose.AddRange(cabin.protoModuleCrew);
			string now = inHere + "/" + cabin.protoModuleCrew.Count;
			foreach (ProtoCrewMember crew in whose) now += "|" + crew.name;
			if (now == known) return;
			known = now;
			while (people.Count < whose.Count)
			{
				int number = people.Count;
				KSPEvent look = new KSPEvent { guiName = "", active = true, guiActive = true, guiActiveUncommand = true, requireFullControl = false };
				BaseEvent button = new BaseEvent(Events, "Move" + number, () => { if (number < whose.Count) Send(whose[number]); }, look);
				Events.Add(button);
				people.Add(button);
			}
			for (int i = 0; i < people.Count; ++i)
			{
				bool isUsed = i < whose.Count && (i >= inHere || cabin.protoModuleCrew.Count < cabin.CrewCapacity);
				people[i].active = people[i].guiActive = isUsed;
				if (isUsed) people[i].guiName = i < inHere ? "Get out: " + whose[i].name : "Get in: " + whose[i].name;
			}
			MonoUtilities.RefreshPartContextWindow(part);
		}

		// The game's own "Transfer Crew" needs a click on another part, and makes all cabins anew, which takes the view away.
		// So inside there are only our buttons.
		public void CheckTransfers()
		{
			bool isUsable = !DeviceMenu.IsInside;
			if (part.crewTransferAvailable == isUsable) return;
			part.crewTransferAvailable = isUsable;
			part.CheckTransferDialog();
			MonoUtilities.RefreshPartContextWindow(part);
		}

		static InternalSeat FreeSeat(Part part)
		{
			if (part.internalModel != null) foreach (InternalSeat seat in part.internalModel.seats) if (seat != null && !seat.taken && seat.seatTransform != null) return seat;
			return null;
		}

		// While somebody is looking around inside, everything has to stay where it is, so only this one kerbal changes seats.
		// If it's the player's own, the view goes along.
		static bool Walk(ProtoCrewMember crew, Part to)
		{
			KerbalIvaAddon walker = KerbalIvaAddon.Instance;
			InternalSeat old = crew.seat, seat = FreeSeat(to);
			Kerbal kerbal = crew.KerbalRef;
			if (walker == null || old == null || seat == null || kerbal == null) return false;
			// FreeIva makes them the size for the new seat on top of the size for the old one
			Vector3 size = kerbal.transform.localScale, was = old.kerbalScale;
			if (was.x > 0 && was.y > 0 && was.z > 0) kerbal.transform.localScale = new Vector3(size.x / was.x, size.y / was.y, size.z / was.z);
			if (CameraManager.Instance.IVACameraActiveKerbal != kerbal) { walker.MoveKerbalToSeat(crew, seat); return true; }
			walker.TargetedSeat = seat;
			walker.Buckle();
			return true;
		}

		// The same steps as the game's own crew transfer
		void Send(ProtoCrewMember crew)
		{
			Part cabin = part.parent;
			bool isOut = part.protoModuleCrew.Contains(crew);
			Part from = isOut ? part : cabin, to = isOut ? cabin : part;
			if (cabin == null || !from.protoModuleCrew.Contains(crew) || to.protoModuleCrew.Count + Frozen(to) >= to.CrewCapacity) return;
			if (DeviceMenu.IsInside)
			{
				if (Walk(crew, to)) { ShowPeople(); return; }
				CameraManager.Instance.SetCameraFlight(); // all cabins are made anew, and the view would be gone with them
			}
			from.RemoveCrewmember(crew);
			to.AddCrewmember(crew);
			GameEvents.onCrewTransferred.Fire(new GameEvents.HostedFromToAction<ProtoCrewMember, Part>(crew, from, to));
			Vessel ship = vessel;
			Vessel.CrewWasModified(ship, ship);
			ship.DespawnCrew();
			StartCoroutine(CallbackUtil.DelayedCallback(1, () => ship.SpawnCrew()));
			ShowPeople();
		}

		// ---- filling it from the rest of the ship ----

		[KSPEvent(guiName = "Fill", active = false, guiActive = true, guiActiveUncommand = true, requireFullControl = false)]
		public void Fill() { moving = 1; ShowButtons(); }

		[KSPEvent(guiName = "Empty", active = false, guiActive = true, guiActiveUncommand = true, requireFullControl = false)]
		public void Empty() { moving = -1; ShowButtons(); }

		[KSPEvent(guiName = "Stop", active = false, guiActive = true, guiActiveUncommand = true, requireFullControl = false)]
		public void Stop() { moving = 0; ShowButtons(); }

		List<PartResource> Movable()
		{
			List<PartResource> all = new List<PartResource>();
			foreach (PartResource resource in part.Resources) if (resource.maxAmount > 0 && resource.info.resourceTransferMode != ResourceTransferMode.NONE && resource.info.resourceFlowMode != ResourceFlowMode.NO_FLOW && resource.resourceName != "ElectricCharge") all.Add(resource);
			return all;
		}

		void FixedUpdate()
		{
			if (moving == 0 || !HighLogic.LoadedSceneIsFlight || part.vessel == null) return;
			double moved = 0;
			foreach (PartResource own in Movable())
			{
				double most = System.Math.Max(0.5, own.maxAmount / 10) * TimeWarp.fixedDeltaTime;
				moved += Move(part, own, moving > 0 ? System.Math.Min(most, own.maxAmount - own.amount) : -System.Math.Min(most, own.amount));
			}
			if (moved < 1e-9) Stop();
		}

		// Brings that much in from the other parts, or takes it out to them if it's less than nothing. Returns how much went.
		public static double Move(Part part, PartResource own, double wanted)
		{
			double left = System.Math.Abs(wanted);
			foreach (Part other in part.vessel.parts)
			{
				if (left < 1e-12) break;
				if (other == part) continue;
				ModuleCabinDevice device = On(other);
				if (device != null && device.moving != 0) continue; // it's busy itself
				PartResource theirs = other.Resources.Get(own.info.id);
				if (theirs == null || !theirs.flowState) continue;
				double amount = System.Math.Min(left, wanted > 0 ? theirs.amount : theirs.maxAmount - theirs.amount);
				if (amount <= 0) continue;
				theirs.amount += wanted > 0 ? -amount : amount;
				own.amount += wanted > 0 ? amount : -amount;
				left -= amount;
			}
			return System.Math.Abs(wanted) - left;
		}

		// How much of what's in it the rest of the ship has no room for
		public static string WontFit(Part part)
		{
			foreach (PartResource own in part.Resources)
			{
				if (own.amount < 0.01 || own.resourceName == "ElectricCharge") continue;
				double room = 0;
				foreach (Part other in part.vessel.parts)
				{
					PartResource theirs = other == part ? null : other.Resources.Get(own.info.id);
					if (theirs != null && theirs.flowState) room += theirs.maxAmount - theirs.amount;
				}
				if (room + 0.01 < own.amount) return own.info.displayName;
			}
			return null;
		}
	}
}
