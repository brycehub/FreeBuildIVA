using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// On every part that can work inside a cabin. If it's in one, it stays out of sight: what the player sees is the object in
	// the cabin. It hangs on the cabin without weight or drag of its own, like the game's own small parts.
	public class ModuleCabinDevice : PartModule, IAirstreamShield
	{
		[KSPField(isPersistant = true)]
		public string inside = ""; // which object in the cabin this is, or nothing for an ordinary part

		// For a part that's one object out of a bigger cabin: which ones to keep, see Borrowed. Its cabin is what you see then.
		[KSPField]
		public string pieces = "";

		// For a fish tank: which fish and how big, whose cabin they come from, and the box they swim in, see Fish
		[KSPField]
		public string fish = "", fishFrom = "";
		[KSPField]
		public Vector3 waterCenter, waterSize;

		// For a workshop: how many of the kerbals in the cabin can work at it, and who does, see WorkshopCrew
		[KSPField]
		public int workers = 0;
		[KSPField(guiName = "At work")]
		public string atWork = "";

		// Props have nothing to click on or bump into. A part that also goes outside gets a box of this size around it, standing on its origin
		[KSPField]
		public Vector3 box;

		public bool IsBorrowed { get { return !string.IsNullOrEmpty(pieces); } }

		public bool IsInside { get { return !string.IsNullOrEmpty(inside); } }

		public static ModuleCabinDevice On(Part part) { return part == null ? null : part.FindModuleImplementing<ModuleCabinDevice>(); }

		public static bool IsHidden(Part part)
		{
			ModuleCabinDevice module = On(part);
			return module != null && module.IsInside;
		}

		int moving; // 1 while filling, -1 while emptying
		float lookAgain, askAgain;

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
			foreach (Light light in part.GetComponentsInChildren<Light>(true)) if (IsOwn(light)) Lamp.Dim(light); // (what's in the cabin goes by whether it's on)
		}

		// Parts hang inside each other's transforms
		bool IsOwn(Component piece) { return piece.GetComponentInParent<Part>() == part; }

		public override void OnLoad(ConfigNode node)
		{
			base.OnLoad(node);
			if (HighLogic.LoadedScene != GameScenes.LOADING) { Tuck(); return; }
			Transform model = part.transform.Find("model");
			if (box == Vector3.zero || model == null || model.GetComponentInChildren<Collider>(true) != null) return;
			BoxCollider made = new GameObject("box").AddComponent<BoxCollider>();
			made.transform.SetParent(model, false);
			made.center = Vector3.up * box.y / 2;
			made.size = box;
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
			if (!IsInside) return;
			Hide();
			Lamp.ShowColours(part);
		}

		void ShowButtons()
		{
			bool isTank = IsInside && HighLogic.LoadedSceneIsFlight && Movable().Count > 0;
			Events["Fill"].active = isTank && moving <= 0;
			Events["Empty"].active = isTank && moving >= 0;
			Events["Stop"].active = isTank && moving != 0;
			Fields["atWork"].guiActive = IsInside && workers > 0;
			if (workers <= 0 || !part.Modules.Contains("ELWorkshop")) return;
			foreach (BaseField field in part.Modules["ELWorkshop"].Fields) if (string.IsNullOrEmpty(field.guiFormat)) field.guiFormat = "0.00"; // or it shows fourteen decimals
		}

		void Update()
		{
			if (!IsInside) return;
			if (part.CrewCapacity > 0 && Time.unscaledTime >= askAgain && HighLogic.LoadedSceneIsFlight)
			{
				askAgain = Time.unscaledTime + 0.2f;
				CheckTransfers();
				ShowPeople();
			}
			if (HighLogic.LoadedSceneIsFlight && part.vessel != null && part.parent == null && part.vessel.rootPart == part) { part.Die(); return; } // the cabin is gone, and so is this
			if (Time.unscaledTime < lookAgain) return;
			lookAgain = Time.unscaledTime + 1; // other mods switch pictures on now and then
			Hide();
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
		public static int Frozen(Part part)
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
			bool isBusy = Freezers.IsBusy(part);
			ProtoCrewMember me = InAndOut.Me(vessel);
			if (inHere + Frozen(part) < part.CrewCapacity)
			{
				if (me != null && !cabin.protoModuleCrew.Contains(me)) whose.Add(me);
				whose.AddRange(cabin.protoModuleCrew);
			}
			string now = isBusy + "/" + inHere + "/" + cabin.protoModuleCrew.Count;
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
				bool isUsed = !isBusy && i < whose.Count && (i >= inHere || cabin.protoModuleCrew.Count < cabin.CrewCapacity || (me != null && InAndOut.SeatOutside(whose[i], part) != null));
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

		// The same steps as the game's own crew transfer
		public void Send(ProtoCrewMember crew)
		{
			Part cabin = part.parent;
			if (Freezers.IsBusy(part)) { Tell("Wait until the freezer is done"); return; }
			bool isOut = part.protoModuleCrew.Contains(crew);
			if (cabin == null) return;
			if (!isOut && part.protoModuleCrew.Count + Frozen(part) >= part.CrewCapacity) { Tell("There's no free seat"); return; }
			if (DeviceMenu.IsInside)
			{
				if (InAndOut.Move(crew, part, isOut)) { ShowPeople(); return; }
				if (isOut && InAndOut.SeatOutside(crew, part) == null) { Tell("There's no free seat"); return; }
				CameraManager.Instance.SetCameraFlight(); // all cabins are made anew, and the view would be gone with them
			}
			Part from = isOut ? part : cabin, to = isOut ? cabin : part;
			if (!isOut) InAndOut.Remember(crew, part);
			InternalSeat seat = part.internalModel == null ? null : isOut ? InAndOut.SeatOutside(crew, part) : InAndOut.SeatIn(part, part.internalModel.transform.position);
			if (isOut && seat != null) to = seat.internalModel.part;
			if (!from.protoModuleCrew.Contains(crew) || to.protoModuleCrew.Count >= to.CrewCapacity) { Tell("There's no free seat"); return; }
			from.RemoveCrewmember(crew);
			if (seat == null || !to.AddCrewmemberAt(crew, to.internalModel.seats.IndexOf(seat))) to.AddCrewmember(crew);
			GameEvents.onCrewTransferred.Fire(new GameEvents.HostedFromToAction<ProtoCrewMember, Part>(crew, from, to));
			Vessel ship = vessel;
			Vessel.CrewWasModified(ship, ship);
			ship.DespawnCrew();
			StartCoroutine(CallbackUtil.DelayedCallback(1, () => ship.SpawnCrew()));
			ShowPeople();
		}

		static void Tell(string message) { ScreenMessages.PostScreenMessage(message, 3, ScreenMessageStyle.UPPER_CENTER); }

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
