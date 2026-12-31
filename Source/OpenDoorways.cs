// FreeBuildIVA: open doorways.
// When two parts with interiors are joined, FreeIva gives each side its own hatch, so you walk through double doors.
// This hides both doors while the parts stay joined, and puts them back when they separate.
// WallRemover.cs then takes out the wall around them.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using FreeIva;
using UnityEngine;

[assembly: AssemblyTitle("FreeBuildIVA")]
[assembly: AssemblyVersion(FreeBuildIVA.OpenDoorways.Version + ".0")]
[assembly: KSPAssembly("FreeBuildIVA", 0, 15, 0)]
[assembly: KSPAssemblyDependency("FreeIva", 0, 2, 0)]

namespace FreeBuildIVA
{
	[KSPAddon(KSPAddon.Startup.Flight, false)]
	public class OpenDoorways : MonoBehaviour
	{
		public const string Version = "0.15.0";
		const int FramesBetweenScans = 5;
		const int ScansBeforeReport = 40; // gives FreeIva time to finish connecting hatches

		readonly Dictionary<FreeIvaHatch, Doorway> doorways = new Dictionary<FreeIvaHatch, Doorway>();
		readonly List<FreeIvaHatch> finished = new List<FreeIvaHatch>();
		readonly OuterCaps caps = new OuterCaps();
		bool hasClearView;
		Settings settings;
		internal static WallRemover Walls;
		int framesUntilScan;
		int scansUntilReport;
		Vessel reportedVessel;
		int reportedPartCount;

		void Start()
		{
			settings = Settings.Load();
			Log("in flight, removeDoors = " + settings.RemoveDoors + ", removeWalls = " + settings.RemoveWalls);
			Walls = new WallRemover();
			StartCoroutine(Walls.Run(() => doorways.Keys, doorways.ContainsKey, settings.KeepsWall, InsideVessel));
		}

		// LateUpdate, so FreeIva has already dealt with any docking or staging this frame
		void LateUpdate()
		{
			if (settings == null) return;
			if (!InsideVessel())
			{
				if (hasClearView) { caps.Update(new FreeIvaHatch[0]); Domes.CloseDoors(); }
				hasClearView = false;
				return;
			}

			// every frame, so a door FreeIva closes never gets drawn
			UpdateExistingDoorways();

			Vessel vessel = FlightGlobals.ActiveVessel;
			if (vessel == null || --framesUntilScan > 0) return;
			framesUntilScan = FramesBetweenScans;

			OpenNewDoorways(vessel);
			Domes.OpenDoors(vessel); // first, the other one works on what this leaves
			caps.Update(OpenHatches(vessel));
			hasClearView = true;
			if (settings.RemoveDoors) ReportWalls(vessel);
		}

		void OnDestroy()
		{
			if (hasClearView) caps.Update(new FreeIvaHatch[0]);
			Domes.CloseDoors();
			Walls = null;
		}

		// Everywhere you can see from one cabin into the next, whether the door is gone or just open
		IEnumerable<FreeIvaHatch> OpenHatches(Vessel vessel)
		{
			foreach (Part part in vessel.parts)
			{
				if (part.internalModel == null || !part.internalModel.gameObject.activeInHierarchy || Domes.IsDome(part.internalModel)) continue; // (domes clear their own)
				foreach (FreeIvaHatch hatch in HatchesIn(part))
				{
					FreeIvaHatch other = hatch.ConnectedHatch;
					if (other != null && other.vessel == hatch.vessel && IsOpenNow(hatch) && IsOpenNow(other)) yield return hatch;
				}
			}
		}

		bool IsOpenNow(FreeIvaHatch hatch) { return doorways.ContainsKey(hatch) || hatch.IsOpen || hatch.DesiredOpen; }

		static bool InsideVessel()
		{
			CameraManager cameras = CameraManager.Instance;
			return cameras != null
				&& (cameras.currentCameraMode == CameraManager.CameraMode.IVA || cameras.currentCameraMode == CameraManager.CameraMode.Internal);
		}

		void UpdateExistingDoorways()
		{
			finished.Clear();
			foreach (KeyValuePair<FreeIvaHatch, Doorway> pair in doorways)
			{
				if (pair.Key == null) // the interior was unloaded
				{
					finished.Add(pair.Key);
				}
				else if (ShouldBeOpen(pair.Key))
				{
					pair.Value.KeepOpen();
				}
				else
				{
					pair.Value.PutDoorBack();
					finished.Add(pair.Key);
					Log("door restored: " + Describe(pair.Key));
				}
			}

			foreach (FreeIvaHatch hatch in finished)
			{
				doorways.Remove(hatch);
			}
		}

		void OpenNewDoorways(Vessel vessel)
		{
			foreach (Part part in vessel.parts)
			{
				if (part.internalModel == null || !part.internalModel.gameObject.activeInHierarchy) continue;

				foreach (FreeIvaHatch hatch in HatchesIn(part))
				{
					if (settings.HasDoorToKeep(hatch)) Doorway.ProtectDoor(hatch);
					if (doorways.ContainsKey(hatch)) continue;
					if (!ShouldBeOpen(hatch))
					{
						if (hatch.ConnectedHatch != null) DoorBack.Give(hatch); // it can be seen from the other side
						continue;
					}

					Doorway doorway = new Doorway(hatch);
					doorways.Add(hatch, doorway);
					Log("door removed: " + Describe(hatch) + " -> " + Describe(hatch.ConnectedHatch) + ", hid " + doorway.HiddenNames);
				}
			}
		}

		static IEnumerable<FreeIvaHatch> HatchesIn(Part part)
		{
			InternalModuleFreeIva module = InternalModuleFreeIva.GetForModel(part.internalModel);
			while (module != null)
			{
				foreach (FreeIvaHatch hatch in module.Hatches)
				{
					if (hatch != null) yield return hatch;
				}
				module = InternalModuleFreeIva.GetForModel(module.SecondaryInternalModel); // centrifuges have two interiors
			}
		}

		bool ShouldBeOpen(FreeIvaHatch hatch)
		{
			FreeIvaHatch other = hatch.ConnectedHatch;
			return other != null
				&& hatch.vessel == other.vessel
				&& IsUsable(hatch) && IsUsable(other)
				&& IsStillJoined(hatch) && IsStillJoined(other)
				&& !settings.KeepsDoor(hatch); // only this side's door: next to an airlock, the airlock keeps its own
		}

		// Never force a hatch FreeIva wouldn't let the player open. In particular, opening one that
		// FreeIva still thinks leads outside would send the kerbal on EVA.
		static bool IsUsable(FreeIvaHatch hatch)
		{
			if (!hatch.gameObject.activeInHierarchy) return false;
			FreeIvaHatch.Interaction interaction = hatch.GetInteraction();
			return interaction == FreeIvaHatch.Interaction.Open || interaction == FreeIvaHatch.Interaction.Close;
		}

		// FreeIva can remember a connection after undocking within one vessel, so check the parts themselves
		static bool IsStillJoined(FreeIvaHatch hatch)
		{
			if (!string.IsNullOrEmpty(hatch.dockingPortNodeName))
			{
				foreach (PartModule module in hatch.part.Modules)
				{
					ModuleDockingNode port = module as ModuleDockingNode;
					if (port != null && port.nodeTransformName == hatch.dockingPortNodeName && port.state != null && port.state.Contains("Docked"))
					{
						return true;
					}
				}
			}

			if (string.IsNullOrEmpty(hatch.attachNodeId)) return false;
			AttachNode node = hatch.part.FindAttachNode(hatch.attachNodeId);
			return node != null && node.attachedPart != null;
		}

		// Lists joined interiors that still have a wall between them. These are the ones the "empty shell" step has to solve.
		void ReportWalls(Vessel vessel)
		{
			if (vessel != reportedVessel || vessel.parts.Count != reportedPartCount)
			{
				reportedVessel = vessel;
				reportedPartCount = vessel.parts.Count;
				scansUntilReport = ScansBeforeReport;
			}
			if (scansUntilReport <= 0 || --scansUntilReport > 0) return;

			int walls = 0;
			foreach (Part part in vessel.parts)
			{
				Part parent = part.parent;
				if (parent == null || !HasInterior(part) || !HasInterior(parent)) continue;

				AttachNode node = part.FindAttachNodeByPart(parent);
				AttachNode parentNode = parent.FindAttachNodeByPart(part);
				if (node == null || parentNode == null) continue; // attached to the side, not end to end

				FreeIvaHatch hatch = HatchAt(part, node);
				FreeIvaHatch parentHatch = HatchAt(parent, parentNode);
				if (hatch != null && parentHatch != null && (doorways.ContainsKey(hatch) || doorways.ContainsKey(parentHatch))) continue;

				++walls;
				Log("still separate: " + NameOf(part) + " (" + node.id + ": " + StateOf(hatch) + ") and "
					+ NameOf(parent) + " (" + parentNode.id + ": " + StateOf(parentHatch) + ")");
			}
			Log("summary: " + doorways.Count + " doors removed, " + walls + " joined interiors still separate");
		}

		static bool HasInterior(Part part)
		{
			return part.internalModel != null && InternalModuleFreeIva.GetForModel(part.internalModel) != null;
		}

		static FreeIvaHatch HatchAt(Part part, AttachNode node)
		{
			foreach (FreeIvaHatch hatch in HatchesIn(part))
			{
				if (hatch.attachNodeId == node.id) return hatch;
			}
			return null;
		}

		static string StateOf(FreeIvaHatch hatch)
		{
			return hatch == null ? "no hatch here" : hatch.internalProp.propName + " " + hatch.GetInteraction();
		}

		static string NameOf(Part part)
		{
			return part.partInfo == null ? part.name : part.partInfo.name;
		}

		internal static string Describe(FreeIvaHatch hatch)
		{
			return NameOf(hatch.part) + "/" + hatch.internalProp.propName;
		}

		internal static void Log(string message)
		{
			Debug.Log("[FreeBuildIVA] " + message);
		}
	}

	// What the player decided for each doorway. The builder keeps these with the craft and answers here (see Boot and Way).
	public static class Choices
	{
		public const int Undecided = -1, WallAndDoor = 0, NoDoor = 1, NoWall = 2;

		// Gets the hatches on both sides
		public static Func<FreeIvaHatch, FreeIvaHatch, int> Ask;

		// Where the one door of a doorway is: 1 on the first hatch's side, 0 on the other side, -1 if the player doesn't mind
		public static Func<FreeIvaHatch, FreeIvaHatch, int> AskSide;

		internal static int SideFor(FreeIvaHatch hatch, FreeIvaHatch other)
		{
			if (AskSide == null) return Undecided;
			try { return AskSide(hatch, other); }
			catch (Exception e)
			{
				OpenDoorways.Log("couldn't look up which way a door opens: " + e.Message);
				return Undecided;
			}
		}

		internal static int For(FreeIvaHatch hatch)
		{
			FreeIvaHatch other = hatch.ConnectedHatch;
			if (Ask == null || other == null) return Undecided;
			try
			{
				int choice = Ask(hatch, other);
				return choice == NoWall && !Builder.Settings.MayRemoveWall(hatch.part, other.part) ? NoDoor : choice;
			}
			catch (Exception e)
			{
				OpenDoorways.Log("couldn't look up a doorway, keeping it shut: " + e.Message);
				return WallAndDoor;
			}
		}
	}

	// Lets the builder show cabins in the VAB the way they'll be in flight, and change them on the spot
	public class JoinedView
	{
		// Whether walls are being worked on right now
		public static bool IsBusy { get { return WallRemover.IsBusy; } }

		// Why a wall couldn't be taken out, or null
		public string ProblemAt(FreeIvaHatch hatch) { return walls.ProblemAt(hatch); }
		public static string ProblemInFlight(FreeIvaHatch hatch) { return OpenDoorways.Walls == null ? null : OpenDoorways.Walls.ProblemAt(hatch); }

		static readonly FieldInfo connected = typeof(FreeIvaHatch).GetField("_connectedHatch", BindingFlags.Instance | BindingFlags.NonPublic);

		readonly WallRemover walls = new WallRemover();
		readonly Settings settings = Settings.Load();
		readonly Dictionary<FreeIvaHatch, Doorway> opened = new Dictionary<FreeIvaHatch, Doorway>();
		readonly List<FreeIvaHatch> noWall = new List<FreeIvaHatch>();

		// What happens to a doorway the player hasn't decided on
		public int Usual(FreeIvaHatch a, FreeIvaHatch b)
		{
			if (!settings.RemoveDoors || settings.KeepsDoorByRule(a) || settings.KeepsDoorByRule(b)) return Choices.WallAndDoor;
			return !settings.RemoveWalls || settings.KeepsWallByRule(a) || settings.KeepsWallByRule(b) ? Choices.NoDoor : Choices.NoWall;
		}

		// These two lead to each other. In flight, FreeIva works that out.
		public void Connect(FreeIvaHatch a, FreeIvaHatch b)
		{
			if (connected == null) return;
			connected.SetValue(a, b);
			connected.SetValue(b, a);
		}

		// Whether the one door these two share is on the first one's side. "side" is what the player chose, or -1.
		public bool IsDoorOnFirst(FreeIvaHatch a, FreeIvaHatch b, int side) { return settings.IsDoorHere(a, b, side); }

		public void Set(FreeIvaHatch a, FreeIvaHatch b, int choice, int side)
		{
			bool isOnFirst = settings.IsDoorHere(a, b, side);
			foreach (FreeIvaHatch hatch in new[] { a, b })
			{
				bool isGone = choice >= Choices.NoDoor || (settings.SingleDoors && (hatch == a) != isOnFirst);
				if (isGone && !opened.ContainsKey(hatch)) opened.Add(hatch, new Doorway(hatch, true));
				else if (!isGone && opened.ContainsKey(hatch))
				{
					opened[hatch].ShowPieces();
					opened.Remove(hatch);
				}
				if (!isGone) DoorBack.Give(hatch);
				if (choice >= Choices.NoWall && !noWall.Contains(hatch)) noWall.Add(hatch);
				else if (choice < Choices.NoWall) noWall.Remove(hatch);
			}
		}

		// A door with nothing on show behind it, like one to a flexible port
		public void ShowDoor(FreeIvaHatch hatch, bool isGone)
		{
			if (isGone && !opened.ContainsKey(hatch)) opened.Add(hatch, new Doorway(hatch, true));
			else if (!isGone && opened.ContainsKey(hatch))
			{
				opened[hatch].ShowPieces();
				opened.Remove(hatch);
			}
		}

		// Has to keep running for as long as the cabins are on show
		public IEnumerator Run()
		{
			return walls.Run(() => noWall, noWall.Contains, hatch => false, () => true);
		}
	}

	// One hatch whose door is hidden, and what it takes to put that door back
	class Doorway
	{
		static readonly FieldInfo doorField = typeof(FreeIvaHatch).GetField("m_doorTransform", BindingFlags.Instance | BindingFlags.NonPublic);
		static readonly PropertyInfo stateProperty = typeof(FreeIvaHatch).GetProperty("CurrentState");
		static readonly PropertyInfo desiredProperty = typeof(FreeIvaHatch).GetProperty("DesiredOpen");

		readonly FreeIvaHatch hatch;
		readonly List<GameObject> hidden = new List<GameObject>();

		public string HiddenNames
		{
			get
			{
				if (hidden.Count == 0) return "nothing (this hatch has no door model)";
				List<string> names = new List<string>();
				foreach (GameObject piece in hidden) names.Add(piece.name);
				return string.Join(", ", names.ToArray());
			}
		}

		public Doorway(FreeIvaHatch hatch, bool isShowOnly = false)
		{
			this.hatch = hatch;
			FindPiecesToHide();
			if (isShowOnly) { HidePieces(); return; }
			KeepOpen();
			LendHandles();
		}

		// If the other side still has its door, it can be worked from this side too: looking at where this side's
		// handle was counts as looking at the other door, even when that has swung away into the other cabin.
		void LendHandles()
		{
			FreeIvaHatch other = hatch.ConnectedHatch;
			if (other == null || handlesField == null) return;
			// with an adapter in between that door is somewhere else entirely, and this spot is right next to other doors
			if (Vector3.Distance(hatch.transform.position, other.transform.position) > FarApart) return;
			List<Transform> own = new List<Transform>();
			foreach (Transform handle in hatch.HandleTransforms ?? new Transform[0]) if (handle != null && !lent.ContainsKey(handle)) own.Add(handle);
			if (own.Count == 0) own.Add(hatch.transform);
			List<Transform> all = new List<Transform>(other.HandleTransforms ?? new Transform[0]);
			if (all.Count == 0) all.Add(other.transform);
			foreach (Transform handle in own)
			{
				if (all.Contains(handle)) continue;
				all.Add(handle);
				lent[handle] = other;
				loaned.Add(handle);
			}
			handlesField.SetValue(other, all.ToArray());
		}

		void TakeHandlesBack()
		{
			foreach (Transform handle in loaned)
			{
				FreeIvaHatch other;
				if (!lent.TryGetValue(handle, out other)) continue;
				lent.Remove(handle);
				if (other == null || other.HandleTransforms == null) continue;
				List<Transform> rest = new List<Transform>(other.HandleTransforms);
				rest.Remove(handle);
				handlesField.SetValue(other, rest.ToArray());
			}
			loaned.Clear();
		}

		const float FarApart = 0.7f;
		readonly List<Transform> loaned = new List<Transform>();
		static readonly FieldInfo handlesField = typeof(FreeIvaHatch).GetField("m_handleTransforms", BindingFlags.Instance | BindingFlags.NonPublic);
		static readonly Dictionary<Transform, FreeIvaHatch> lent = new Dictionary<Transform, FreeIvaHatch>(); // handles, and the hatch they work now

		void FindPiecesToHide()
		{
			// FreeIva may have hidden the door already, so take it whether or not it's showing
			Transform door = DoorOf(hatch);
			if (door != null && door != hatch.transform) hidden.Add(door.gameObject);

			// Handles and window panes aren't always attached to the door, and would be left floating in the doorway
			if (hatch.HandleTransforms != null)
			{
				foreach (Transform handle in hatch.HandleTransforms) if (handle != null && !lent.ContainsKey(handle)) AddLoosePiece(handle, door);
			}
			if (hatch.internalProp.hasModel) // otherwise the "window" could belong to the whole cabin
			{
				if (hatch.m_windowRenderer != null) AddLoosePiece(hatch.m_windowRenderer.transform, door);
				foreach (MeshRenderer renderer in hatch.GetComponentsInChildren<MeshRenderer>())
				{
					if (renderer.name == "window") AddLoosePiece(renderer.transform, door);
				}
			}

			// Some interiors list extra objects that block the way. FreeIva hides these itself but can't always bring them back.
			if (hatch.HideWhenOpen != null)
			{
				foreach (MeshRenderer renderer in hatch.internalModel.GetComponentsInChildren<MeshRenderer>(true))
				{
					if (!renderer.gameObject.activeSelf && !hatch.IsOpen) continue;
					foreach (FreeIvaHatch.ObjectToHide item in hatch.HideWhenOpen.objects)
					{
						if (renderer.name == item.name && Vector3.Distance(renderer.transform.localPosition, item.position) < 0.15f
							&& !hidden.Contains(renderer.gameObject))
						{
							hidden.Add(renderer.gameObject);
						}
					}
				}
			}
		}

		void AddLoosePiece(Transform piece, Transform door)
		{
			if (piece == null || !piece.gameObject.activeSelf || hidden.Contains(piece.gameObject)) return;
			if (hatch.transform.IsChildOf(piece)) return;
			if (door != null && (piece.IsChildOf(door) || door.IsChildOf(piece))) return;

			// the tunnel between the two parts has to stay
			Transform tube = hatch.tubeTransform;
			if (tube != null && (piece.IsChildOf(tube) || tube.IsChildOf(piece))) return;

			hidden.Add(piece.gameObject);
		}

		public void KeepOpen()
		{
			// Not SetOpened, because that would open the door on the other side too, and an airlock keeps its door
			if (!hatch.IsOpen)
			{
				stateProperty.SetValue(hatch, FreeIvaHatch.State.Open, null);
				desiredProperty.SetValue(hatch, true, null);
			}
			HidePieces();
			if (hatch.enabled) hatch.enabled = false; // stops FreeIva showing "Open hatch" in an empty doorway
		}

		void HidePieces()
		{
			foreach (GameObject piece in hidden)
			{
				if (piece != null && piece.activeSelf) piece.SetActive(false);
			}
		}

		public void ShowPieces()
		{
			foreach (GameObject piece in hidden)
			{
				if (piece != null) piece.SetActive(true);
			}
		}

		public void PutDoorBack()
		{
			TakeHandlesBack();
			ShowPieces();
			Shut(hatch);
		}

		// FreeIva can hide a door because of what's on the other side of it. It switches the hatch off when it does.
		public static void ProtectDoor(FreeIvaHatch hatch)
		{
			if (hatch.enabled || hatch.ConnectedHatch == null) return;
			hatch.hideDoorWhenConnected = false;
			Transform door = DoorOf(hatch);
			if (door != null) door.gameObject.SetActive(true);
			Shut(hatch);
			OpenDoorways.Log("door kept: " + OpenDoorways.Describe(hatch));
		}

		static void Shut(FreeIvaHatch hatch)
		{
			hatch.enabled = true;
			hatch.SetOpened(false, false);

			// FreeIva skips the collision of doors that are still out of sight
			Transform door = DoorOf(hatch);
			if (door == null) return;
			foreach (Collider collider in door.GetComponentsInChildren<Collider>(true))
			{
				if (collider.gameObject.layer == 16) collider.enabled = true;
			}
		}

		internal static Transform DoorOf(FreeIvaHatch hatch)
		{
			return doorField == null ? null : doorField.GetValue(hatch) as Transform;
		}
	}

	class Settings
	{
		public bool RemoveDoors;
		public bool RemoveWalls;
		public bool KeepAirlockDoors = true;
		public bool SingleDoors = true;
		readonly List<string> keepDoorsOnParts = new List<string>();
		readonly List<string> keepDoorsOnHatches = new List<string>();
		readonly List<string> keepWallsOnParts = new List<string>();

		public static Settings Load()
		{
			Settings settings = new Settings();
			foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("FREEBUILDIVA"))
			{
				node.TryGetValue("removeDoors", ref settings.RemoveDoors);
				node.TryGetValue("removeWalls", ref settings.RemoveWalls);
				node.TryGetValue("singleDoors", ref settings.SingleDoors);
				node.TryGetValue("keepAirlockDoors", ref settings.KeepAirlockDoors);
				settings.keepWallsOnParts.AddRange(node.GetValues("keepWallsOnPart"));
				settings.keepDoorsOnParts.AddRange(node.GetValues("keepDoorsOnPart"));
				settings.keepDoorsOnHatches.AddRange(node.GetValues("keepDoorsOnHatch"));
			}
			return settings;
		}

		// FreeIva takes some doors away for good, because of what's on the other side. Not if there should be one.
		public bool HasDoorToKeep(FreeIvaHatch hatch) { return !hatch.enabled && ((RemoveDoors && KeepsAirlockDoor(hatch)) || HasDoor(hatch)) && KeepsDoor(hatch); }

		// What the player chose for this doorway counts first
		public bool KeepsDoor(FreeIvaHatch hatch)
		{
			if (FlexTunnel.IsStart(hatch)) return false;
			if (!MayKeepDoor(hatch)) return false;
			// every hatch comes with a door of its own, but one per doorway is enough
			FreeIvaHatch other = hatch.ConnectedHatch;
			return !SingleDoors || other == null || !MayKeepDoor(other) || IsDoorHere(hatch, other, Choices.SideFor(hatch, other));
		}

		bool MayKeepDoor(FreeIvaHatch hatch)
		{
			int choice = Choices.For(hatch);
			return choice != Choices.Undecided ? choice < Choices.NoDoor : !RemoveDoors || KeepsDoorByRule(hatch);
		}

		// Which of two joined hatches gets to keep its door
		public bool IsDoorHere(FreeIvaHatch hatch, FreeIvaHatch other, int side)
		{
			bool here = HasDoor(hatch), there = HasDoor(other);
			if (here != there) return here;
			if (side >= 0) return side == 1;
			here = KeepsAirlockDoor(hatch);
			there = KeepsAirlockDoor(other);
			if (here != there) return here;
			if (other.part.parent == hatch.part) return true;
			if (hatch.part.parent == other.part) return false;
			return hatch.GetInstanceID() > other.GetInstanceID();
		}

		static bool HasDoor(FreeIvaHatch hatch)
		{
			Transform door = Doorway.DoorOf(hatch);
			return door != null && door != hatch.transform && !hatch.hideDoorWhenConnected;
		}

		public bool KeepsWall(FreeIvaHatch hatch)
		{
			int choice = Choices.For(hatch);
			if (FlexTunnel.IsIn(hatch)) return true; // it moves
			return choice != Choices.Undecided ? choice < Choices.NoWall : !RemoveDoors || !RemoveWalls || KeepsWallByRule(hatch);
		}

		public bool KeepsDoorByRule(FreeIvaHatch hatch)
		{
			AvailablePart part = hatch.part.partInfo;
			return keepDoorsOnHatches.Contains(hatch.internalProp.propName)
				|| (part != null && (keepDoorsOnParts.Contains(part.name) || KeepsAirlockDoor(hatch)));
		}

		public bool KeepsAirlockDoor(FreeIvaHatch hatch)
		{
			return KeepAirlockDoors && hatch.part.partInfo != null && IsAirlock(hatch.part.partInfo);
		}

		public bool KeepsWallByRule(FreeIvaHatch hatch)
		{
			return KeepsDoorByRule(hatch) || FlexTunnel.IsIn(hatch) || (hatch.part.partInfo != null && keepWallsOnParts.Contains(hatch.part.partInfo.name));
		}

		static bool IsAirlock(AvailablePart part)
		{
			return SaysAirlock(part.name) || SaysAirlock(part.title);
		}

		static bool SaysAirlock(string text)
		{
			return text != null && text.IndexOf("airlock", System.StringComparison.OrdinalIgnoreCase) >= 0;
		}
	}
}
