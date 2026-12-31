using System.Collections;
using System.Collections.Generic;
using System;
using System.Reflection;
using FreeIva;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FreeBuildIVA.Builder
{
	// Where editing happens: a copy of the cabins in the VAB, or the real ones in flight
	public abstract class Stage
	{
		public Camera Camera;
		public string Problem;

		public abstract ControlTypes Locks { get; }
		public abstract bool IsAlive { get; }
		public abstract string MoveHint { get; }
		public abstract IEnumerator Enter(Part part, List<Room> rooms);
		public abstract void Leave(List<Room> rooms, bool hasChanged);
		public abstract bool IsHangar { get; }
		public virtual Vessel Vessel { get { return null; } }
		public abstract bool Fit(List<Room> rooms, List<Device> gone); // puts the real parts of things that work where they belong
		public abstract void GoTo(Room room);
		public virtual bool CanSettleIn { get { return false; } } // whether the starting spot may still be changed
		public virtual void Update(bool isTyping) { }
		public virtual IEnumerator Settle() { yield break; } // anything that has to finish before the player can grab things
		public virtual IEnumerator Background() { yield break; } // anything that has to keep running
		public abstract List<Way> FindWays(List<Room> rooms);
		public virtual void ShowPort(Room.HatchInfo hatch, bool isOpen) { } // the door to a flexible port. In flight OpenDoorways sees to it.
		public virtual void Show(Way way) { } // after the player changed it
		public virtual string ProblemAt(Way way) { return null; }
		public abstract bool HasGravity { get; set; }
		public virtual bool IsAtLadder { get { return Flyer != null && Flyer.IsAtLadder; } }
		public virtual Flyer Flyer { get { return null; } }
		public virtual Room RoomOf(Part part) { return null; }
		public virtual bool IsPlayer(ProtoCrewMember crew) { return false; }

		// A good first look: from one end, towards the other
		protected static void Entrance(Room room, out Vector3 position, out Vector3 forward)
		{
			Vector3 size = room.Bounds.size, up = room.Up;
			size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
			if (room.IsRing) { StandInRing(room, out position, out forward); return; }
			Vector3 front = room.Front, side = Vector3.Cross(up, front);
			float along = Mathf.Abs(Vector3.Dot(size, front)), across = Mathf.Abs(Vector3.Dot(size, side));
			Vector3 way = along >= across * 0.8f ? front : side;
			float length = Mathf.Max(along, across);
			position = room.Bounds.center - way * Mathf.Max(0, length * 0.5f - 0.55f) * 0.8f;
			forward = way;
			FindRoom(room, ref position, ref forward);
		}

		// On the floor of a ring, where there's the most space
		static void StandInRing(Room room, out Vector3 position, out Vector3 forward)
		{
			List<Vector3> stands = room.Stands();
			position = stands[0];
			forward = room.FrontAt(position);
			bool backs = Physics.queriesHitBackfaces;
			Physics.queriesHitBackfaces = true;
			Physics.SyncTransforms();
			try
			{
				float best = 0;
				foreach (Vector3 at in stands)
				{
					Vector3 look;
					float space = Space(room, at, out look);
					if (space <= best) continue;
					best = space;
					position = at;
					forward = look;
				}
			}
			finally { Physics.queriesHitBackfaces = backs; }
		}

		static readonly Vector3[] ways = MakeWays();

		static Vector3[] MakeWays()
		{
			List<Vector3> all = new List<Vector3>();
			for (int x = -1; x <= 1; ++x) for (int y = -1; y <= 1; ++y) for (int z = -1; z <= 1; ++z) if (x != 0 || y != 0 || z != 0) all.Add(new Vector3(x, y, z).normalized);
			return all.ToArray();
		}

		// Somewhere with space around it, not in the middle of a cupboard. Works once the cabin can be pointed at.
		static void FindRoom(Room room, ref Vector3 position, ref Vector3 forward)
		{
			bool backs = Physics.queriesHitBackfaces;
			Physics.queriesHitBackfaces = true;
			Physics.SyncTransforms();
			try
			{
				Vector3 half = room.Bounds.extents, up = room.Up, first = position;
				float best = 0;
				for (int i = 0; i < 7 * 5 * 3 + 1; ++i)
				{
					Vector3 at = first;
					if (i > 0)
					{
						// a grid over the cabin, fine along its length
						Vector3 front = room.Front, side = Vector3.Cross(up, front);
						int n = i - 1;
						at = room.Bounds.center + front * Along(half, front) * ((n % 7) - 3) * 0.28f + side * Along(half, side) * ((n / 7 % 5) - 2) * 0.33f + up * Along(half, up) * ((n / 35) - 1) * 0.3f;
					}
					Vector3 look;
					float space = Space(room, at, out look);
					if (i == 0 && space > 0.3f) space += 0.5f; // the usual spot is fine if there's room
					if (space <= best) continue;
					best = space;
					position = at;
					if (i > 0 || space < 0.8f) forward = look;
				}
			}
			finally { Physics.queriesHitBackfaces = backs; }
		}

		static float Along(Vector3 half, Vector3 axis) { return Mathf.Abs(Vector3.Dot(half, axis)); }

		// How much space there is around a point; 0 if it's inside something or outside of the cabin
		static float Space(Room room, Vector3 at, out Vector3 look)
		{
			Quaternion turn = room.TurnTo(at);
			look = turn * room.Front;
			float nearest = 3, furthest = 0;
			int open = 0;
			Vector3 world = room.Root.TransformPoint(at);
			foreach (Vector3 usual in ways)
			{
				RaycastHit hit;
				Vector3 way = turn * usual;
				if (!Physics.Raycast(world, room.Root.rotation * way, out hit, 12, 1 << Session.PickLayer)) { if (++open > 6) return 0; continue; }
				if (Vector3.Dot(hit.normal, room.Root.rotation * way) > 0) return 0; // the back of something
				nearest = Mathf.Min(nearest, hit.distance);
				if (Mathf.Abs(Vector3.Dot(usual, room.Up)) > 0.1f || hit.distance <= furthest) continue;
				furthest = hit.distance;
				look = way;
			}
			return open == ways.Length || nearest < 0.12f ? 0 : Mathf.Min(nearest, 0.6f) + Mathf.Min(furthest, 3) * 0.15f;
		}
	}

	// Swings a door open and shut in the hangar, the way FreeIva does in flight
	public class Swing : MonoBehaviour
	{
		Animation motion;
		string clip;
		Transform door;
		float now, goal, most = 1;

		// Returns false if this hatch can't move
		public static bool Move(Room.HatchInfo hatch, bool isOpen)
		{
			if (hatch.Hatch == null || hatch.Prop == null || hatch.Door == null) return false;
			Swing swing = hatch.Prop.GetComponent<Swing>();
			if (swing == null)
			{
				if (!isOpen) return true; // still shut
				Animation motion = hatch.Hatch.m_animationComponent ?? hatch.Prop.GetComponentInChildren<Animation>(true);
				if (motion == null || string.IsNullOrEmpty(hatch.Hatch.openAnimationName) || motion[hatch.Hatch.openAnimationName] == null) return false;
				swing = hatch.Prop.gameObject.AddComponent<Swing>();
				swing.motion = motion;
				swing.clip = hatch.Hatch.openAnimationName;
				swing.door = hatch.Door;
				swing.most = Mathf.Clamp01(hatch.Hatch.openAnimationLimit);
			}
			swing.goal = isOpen ? swing.most : 0;
			swing.enabled = true;
			return true;
		}

		void Update()
		{
			AnimationState state = motion[clip];
			now = Mathf.MoveTowards(now, goal, Time.unscaledDeltaTime / Mathf.Max(0.3f, state.length));
			state.enabled = true;
			state.weight = 1;
			state.speed = 0;
			state.normalizedTime = now;
			motion.Sample();
			state.enabled = false;
			// you don't bump into a door that's moving or open
			foreach (Collider part in door.GetComponentsInChildren<Collider>(true)) if (part.gameObject.layer == 16) part.enabled = now <= 0;
			if (now == goal) enabled = false;
		}
	}

	public class HangarStage : Stage
	{
		// far away from the building, so nothing of it gets in the way
		static readonly Vector3 place = new Vector3(0, 1000, 0);

		readonly Dictionary<Part, Room> byPart = new Dictionary<Part, Room>(), cores = new Dictionary<Part, Room>(); // the still middles of centrifuges
		readonly List<Camera> cameras = new List<Camera>();
		readonly List<int> masks = new List<int>(), events = new List<int>();
		GameObject root;
		Flyer flyer;

		public override ControlTypes Locks { get { return ControlTypes.All; } }
		public override bool IsHangar { get { return true; } }
		public override bool Fit(List<Room> rooms, List<Device> gone) { return EditorLogic.fetch != null && EditorLogic.fetch.ship != null && HighLogic.LoadedSceneIsEditor && Devices.Build(rooms); }
		public override bool IsAlive { get { return flyer != null && HighLogic.LoadedSceneIsEditor; } }
		public override string MoveHint { get { return "<b>Right mouse</b> look   <b>WASD</b> move   " + (HasGravity ? "<b>F</b> doors" : "<b>Shift / Ctrl</b> up, down"); } }
		public override Room RoomOf(Part part) { Room room; return part != null && byPart.TryGetValue(part, out room) ? room : null; }

		public override IEnumerator Enter(Part part, List<Room> rooms)
		{
			root = new GameObject("InteriorBuilder cabins");
			root.transform.position = place;
			List<Part> parts = new List<Part>();
			if (EditorLogic.fetch.ship != null) parts.AddRange(EditorLogic.fetch.ship.parts);
			if (!parts.Contains(part)) { parts.Clear(); parts.Add(part); }
			float frame = Time.realtimeSinceStartup;
			foreach (Part each in parts)
			{
				Room room = Build(each, part, false);
				if (room != null)
				{
					rooms.Add(room);
					byPart.Add(each, room);
					Room core = room.IsRing ? Build(each, part, true) : null;
					if (core != null) { rooms.Add(core); cores.Add(each, core); }
				}
				if (Time.realtimeSinceStartup - frame > 0.05f) { yield return null; frame = Time.realtimeSinceStartup; }
			}
			Room.SettleUps(rooms);
			Room first = RoomOf(part);
			if (first == null) { Problem = "That part has no interior to edit"; yield break; }
			FindDoors();
			yield return null;

			foreach (string name in new[] { "GalaxyCamera", "sceneryCam", "Main Camera", "markerCam" })
			{
				foreach (Camera camera in Camera.allCameras)
				{
					if (camera.name != name) continue;
					cameras.Add(camera);
					masks.Add(camera.cullingMask);
					events.Add(camera.eventMask);
					camera.cullingMask = 0;
					camera.eventMask = 0;
				}
			}
			Vector3 position, forward;
			Entrance(first, out position, out forward);
			flyer = Flyer.Create(first.Root.TransformPoint(position), first.Root.rotation * forward, first.Root.rotation * first.UpAt(position));
			flyer.SetUp(first.Root.rotation * first.UpAt(position), first);
			if (hasOutside) flyer.LookOutside(Domes.OutsideLayer);
			flyer.SetGravity(Settings.GravityInHangar);
			Camera = flyer.Camera;
		}

		// One cabin that won't open shouldn't keep the others shut
		Room Build(Part part, Part center, bool isCore)
		{
			try { return BuildCopy(part, center, isCore); }
			catch (Exception error) { Debug.LogError("[FreeBuildIVA] couldn't show the inside of " + part.partInfo.title + ": " + error); return null; }
		}

		Room BuildCopy(Part part, Part center, bool isCore)
		{
			ModuleInteriorLayout module = ModuleCabinDevice.IsHidden(part) ? null : ModuleInteriorLayout.On(part);
			string name = module == null ? null : module.InteriorName;
			if (name == null) return null;
			ConfigNode config = part.partInfo.internalConfig ?? new ConfigNode();
			if (isCore) name = Ring.CoreOf(name);
			InternalModel prefab = PartLoader.GetInternalPart(name);
			if (prefab == null) return null;

			InternalModel model = Object.Instantiate(prefab); // switched off, so nothing in it has started yet
			model.gameObject.name = prefab.internalName;
			model.transform.SetParent(root.transform, false);
			model.transform.localPosition = part.transform.position - center.transform.position;
			model.transform.localRotation = part.transform.rotation * Quaternion.Euler(90, 0, 180);
			model.part = part;
			if (config.GetValue("name") == name && (config.HasValue("offset") || config.HasValue("scaleAll"))) model.Load(config);
			Domes.TakeOff(model, part);
			Room room = Room.Create(model, part, false);
			Room.Strip(model.gameObject, true);
			foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true)) if (Room.IsMask(renderer)) renderer.enabled = false; // these blot out the cabin next door
			if (Domes.IsDome(model) && !isCore) ShowOutside(model, part);
			model.gameObject.SetActive(true);
			Hold.Install(room);
			room.Apply(module.Find(name), true);
			room.SealExits();
			Elevator.Install(room);
			return room;
		}

		bool hasOutside;

		// Daylight from above, for the parts only: the cabins have their own light
		void LightOutside(Part part)
		{
			Light sun = new GameObject("InteriorBuilder daylight").AddComponent<Light>();
			sun.transform.SetParent(root.transform, false);
			sun.transform.rotation = part.transform.rotation * Quaternion.Euler(55, 30, 0);
			sun.type = LightType.Directional;
			sun.intensity = 0.6f;
			sun.shadows = LightShadows.None;
			sun.cullingMask = 1 << Domes.OutsideLayer;
		}

		// Under a dome you see the part itself around you
		void ShowOutside(InternalModel model, Part part)
		{
			try
			{
				Domes.CloseWalls(model, part);
				GameObject outside = Domes.Outside(model, part);
				if (outside == null) return;
				outside.transform.SetParent(root.transform, false);
				outside.transform.localPosition = model.transform.localPosition;
				outside.transform.localRotation = part.transform.rotation;
				if (!hasOutside) LightOutside(part);
				hasOutside = true;
			}
			catch (Exception error) { Debug.LogError("[FreeBuildIVA] couldn't show the outside of " + part.partInfo.title + ": " + error); }
		}

		readonly List<Way> ways = new List<Way>();
		readonly JoinedView walls = new JoinedView();

		// Hatches that lead from one cabin into the next
		void FindDoors()
		{
			List<KeyValuePair<Part, Room>> all = new List<KeyValuePair<Part, Room>>(byPart);
			all.AddRange(cores);
			foreach (KeyValuePair<Part, Room> pair in all)
			{
				foreach (Room.HatchInfo hatch in pair.Value.Hatches)
				{
					Part cabin;
					AttachNode arrival;
					if (!Passage.Find(pair.Key, hatch.Node, out cabin, out arrival)) continue;
					Room other = cores.TryGetValue(cabin, out other) ? other : RoomOf(cabin); // a ring itself leads nowhere, its core does
					if (other == null) continue;
					foreach (Room.HatchInfo facing in other.Hatches)
					{
						if (facing.Node != arrival.id) continue;
						bool isKnown = false;
						foreach (Way known in ways) isKnown |= known.HatchA == facing && known.HatchB == hatch;
						if (isKnown) continue;
						Way way = new Way { A = pair.Value, HatchA = hatch, B = other, HatchB = facing };
						walls.Connect(hatch.Hatch, facing.Hatch);
						way.Usual = walls.Usual(hatch.Hatch, facing.Hatch);
						ways.Add(way);
					}
				}
			}
			foreach (Way way in ways) if (way.State == Way.Closed) Show(way); // one door each
			foreach (KeyValuePair<Part, Room> pair in all) foreach (Room.HatchInfo hatch in pair.Value.Hatches) FitTunnel(hatch, FacingOf(hatch));
		}

		Room.HatchInfo FacingOf(Room.HatchInfo hatch)
		{
			foreach (Way way in ways) if (way.HatchA == hatch) return way.HatchB; else if (way.HatchB == hatch) return way.HatchA;
			return null;
		}

		// Every hatch comes with a tunnel a metre long. In flight FreeIva stretches it halfway to the hatch on the other
		// side, or puts it away if there's none. Without that it would stick out into the next cabin.
		static void FitTunnel(Room.HatchInfo hatch, Room.HatchInfo facing)
		{
			Transform tunnel = hatch.Hatch == null ? null : hatch.Hatch.tubeTransform;
			if (tunnel == null) return;
			tunnel.localScale = Vector3.one;
			float length = 0;
			if (facing != null && facing.Prop != null)
			{
				Transform other = facing.Hatch == null ? null : facing.Hatch.tubeTransform;
				Vector3 end = other == null ? facing.Prop.position : Vector3.Lerp(tunnel.position, other.position, 0.5f);
				length = Vector3.Dot(end - tunnel.position, tunnel.TransformDirection(Vector3.down)) / tunnel.TransformVector(Vector3.down).magnitude;
			}
			if (length > 0) tunnel.localScale = new Vector3(1, length, 1);
			tunnel.gameObject.SetActive(length > 0);
		}

		public override List<Way> FindWays(List<Room> rooms) { return ways; }
		public override void ShowPort(Room.HatchInfo hatch, bool isOpen) { if (hatch.Hatch != null) walls.ShowDoor(hatch.Hatch, isOpen); }

		public override IEnumerator Background() { return walls.Run(); }

		public override void Show(Way way)
		{
			int state = way.State;
			way.IsDoorAtA = walls.IsDoorOnFirst(way.HatchA.Hatch, way.HatchB.Hatch, way.DoorSide);
			bool isOpen = state == Way.Closed && way.IsAjar;
			foreach (Room.HatchInfo hatch in new[] { way.HatchA, way.HatchB })
			{
				bool hasDoor = (hatch == way.HatchA) == way.IsDoorAtA;
				if (!Swing.Move(hatch, isOpen && hasDoor) && isOpen && hasDoor) state = Way.NoDoor; // can't swing, so it just goes away
			}
			walls.Set(way.HatchA.Hatch, way.HatchB.Hatch, state, way.DoorSide);
		}

		public override string ProblemAt(Way way) { return walls.ProblemAt(way.HatchA.Hatch); }

		public override Flyer Flyer { get { return flyer; } }
		public override bool HasGravity { get { return flyer.Gravity; } set { flyer.SetGravity(value); } }

		public override void GoTo(Room room)
		{
			Vector3 position, forward;
			Entrance(room, out position, out forward);
			flyer.Go(room.Root.TransformPoint(position), room.Root.rotation * forward, room.Root.rotation * room.UpAt(position));
			flyer.SetUp(room.Root.rotation * room.UpAt(position), room);
		}

		public override void Update(bool isTyping) { flyer.IsTyping = isTyping; }
		public override bool CanSettleIn { get { return !flyer.HasMoved; } }

		public override void Leave(List<Room> rooms, bool hasChanged)
		{
			for (int i = 0; i < cameras.Count; ++i)
			{
				if (cameras[i] == null) continue;
				cameras[i].cullingMask = masks[i];
				cameras[i].eventMask = events[i];
			}
			if (flyer != null) Object.Destroy(flyer.gameObject);
			if (root != null) Object.Destroy(root);
			if (!hasChanged || EditorLogic.fetch == null || EditorLogic.fetch.ship == null || !HighLogic.LoadedSceneIsEditor) return;
			EditorLogic.fetch.SetBackup(); // so the VAB's own undo knows about it too
			RefreshCrewTab();
		}

		static void RefreshCrewTab()
		{
			MethodInfo refresh = typeof(EditorLogic).GetMethod("RefreshCrewAssignment", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
			if (refresh == null || ShipConstruction.ShipManifest == null) return;
			Func<PartCrewManifest, bool> keep = seats => true;
			refresh.Invoke(EditorLogic.fetch, new object[] { EditorLogic.fetch.ship.SaveShip(), keep });
		}
	}

	public class FlightStage : Stage
	{
		Flyer flyer; // only when nobody is aboard to walk around
		readonly List<Part> opened = new List<Part>();
		KerbalIvaAddon.GetInputDelegate input;
		Part start; // the cabin this began in
		Vessel vessel { get { return start == null ? null : start.vessel; } } // another one once it docks or undocks

		public override bool IsHangar { get { return false; } }
		public override Vessel Vessel { get { return vessel; } }
		public override bool Fit(List<Room> rooms, List<Device> gone) { if (HighLogic.LoadedSceneIsFlight && vessel != null && vessel.loaded) Devices.Rearrange(rooms, gone); return false; }

		bool isTyping, isWalking;
		int eventMask;

		public override ControlTypes Locks { get { return ControlTypes.ALL_SHIP_CONTROLS | ControlTypes.CAMERAMODES | ControlTypes.PAUSE | ControlTypes.MAP_TOGGLE | ControlTypes.TIMEWARP | ControlTypes.QUICKSAVE | ControlTypes.QUICKLOAD | ControlTypes.VESSEL_SWITCHING; } }
		public override string MoveHint { get { return "<b>Right mouse</b> look   <b>WASD</b> move" + (HasGravity ? "   <b>F</b> doors" : "   <b>Shift / Ctrl</b> up, down"); } }

		public override bool IsAlive
		{
			get
			{
				if (!HighLogic.LoadedSceneIsFlight || Camera == null || vessel == null) return false;
				return !isWalking || (CameraManager.Instance.currentCameraMode == CameraManager.CameraMode.IVA && KerbalIvaAddon.Instance != null && !KerbalIvaAddon.Instance.buckled);
			}
		}

		public override IEnumerator Enter(Part part, List<Room> rooms)
		{
			start = part;
			// right after loading, crew take a few seconds to get their bearings
			ProtoCrewMember who = Walker(part);
			for (float until = Time.realtimeSinceStartup + 6; who == null && vessel.GetCrewCount() > 0 && Time.realtimeSinceStartup < until; who = Walker(part)) yield return null;
			if (who != null)
			{
				if (CameraManager.Instance.currentCameraMode != CameraManager.CameraMode.IVA)
				{
					CameraManager.Instance.SetCameraIVA(who.KerbalRef, true);
					for (int i = 0; i < 90 && CameraManager.Instance.currentCameraMode != CameraManager.CameraMode.IVA; ++i) yield return null;
				}
				for (int i = 0; i < 4; ++i) yield return null; // FreeIva notices on its next update
				KerbalIvaAddon addon = KerbalIvaAddon.Instance;
				if (addon != null && CameraManager.Instance.currentCameraMode == CameraManager.CameraMode.IVA)
				{
					if (addon.buckled) addon.Unbuckle(false);
					yield return null;
					isWalking = !addon.buckled;
				}
			}
			OpenCabins(vessel);
			yield return null;
			foreach (Part each in vessel.parts)
			{
				if (each.internalModel == null || !each.internalModel.gameObject.activeInHierarchy || ModuleInteriorLayout.On(each) == null || ModuleCabinDevice.IsHidden(each)) continue;
				rooms.Add(Room.Of(each.internalModel) ?? Room.Create(each.internalModel, each, true));
				InternalModel core = Ring.LiveCore(each.internalModel);
				if (core != null && core.gameObject.activeInHierarchy) rooms.Add(Room.Of(core) ?? Room.Create(core, each, true));
			}
			Room.SettleUps(rooms);
			Room first = RoomOf(part);
			if (first == null) { Problem = "That part has no interior to edit"; yield break; }

			if (isWalking)
			{
				Camera = InternalCamera.Instance.GetComponent<Camera>();
				eventMask = Camera.eventMask;
				input = KerbalIvaAddon.GetInput;
				KerbalIvaAddon.GetInput = Filter;
				HideTutorial();
				if (FreeIva.FreeIva.CurrentPart != part) GoTo(first);
			}
			else
			{
				Vector3 position, forward;
				Entrance(first, out position, out forward);
				flyer = Flyer.Create(first.Root.TransformPoint(position), first.Root.rotation * forward, first.Root.rotation * first.UpAt(position));
				flyer.SetUp(first.Root.rotation * first.UpAt(position), first);
				flyer.SetGravity(vessel.LandedOrSplashed || Ring.IsSpinning(first));
				Camera = flyer.Camera;
			}
		}

		public override bool IsPlayer(ProtoCrewMember crew) { return isWalking && KerbalIvaAddon.Instance != null && KerbalIvaAddon.Instance.ActiveKerbal == crew; }

		static void HideTutorial()
		{
			Type type = typeof(KerbalIvaAddon).Assembly.GetType("FreeIva.GuiTutorial");
			FieldInfo field = type == null ? null : type.GetField("Active", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
			if (field != null) field.SetValue(null, false);
		}

		// Walls start coming out as soon as someone looks inside. Let that finish first.
		public override IEnumerator Settle()
		{
			int quiet = 0;
			for (float until = Time.realtimeSinceStartup + 8; quiet < 12 && Time.realtimeSinceStartup < until;)
			{
				quiet = JoinedView.IsBusy ? 0 : quiet + 1;
				yield return null;
			}
		}

		public override List<Way> FindWays(List<Room> rooms)
		{
			List<Way> ways = new List<Way>();
			foreach (Room room in rooms)
			{
				foreach (Room.HatchInfo hatch in room.Hatches)
				{
					FreeIvaHatch facing = hatch.Hatch == null ? null : hatch.Hatch.ConnectedHatch;
					Room other = facing == null ? null : Room.Of(facing.internalModel);
					if (other == null || !rooms.Contains(other)) continue;
					foreach (Room.HatchInfo info in other.Hatches)
					{
						if (info.Hatch != facing) continue;
						bool isKnown = false;
						foreach (Way known in ways) isKnown |= known.HatchA == info && known.HatchB == hatch;
						if (isKnown) continue;
						Way way = new Way { A = room, HatchA = hatch, B = other, HatchB = info, Usual = rules.Usual(hatch.Hatch, facing) };
						Show(way);
						ways.Add(way);
					}
				}
			}
			return ways;
		}

		readonly JoinedView rules = new JoinedView();

		// OpenDoorways moves the door by itself, this only finds out where to
		public override void Show(Way way) { way.IsDoorAtA = rules.IsDoorOnFirst(way.HatchA.Hatch, way.HatchB.Hatch, way.DoorSide); }

		public override string ProblemAt(Way way) { return JoinedView.ProblemInFlight(way.HatchA.Hatch); }

		public override Flyer Flyer { get { return flyer; } }

		public override bool HasGravity
		{
			get { return isWalking ? KerbalIvaAddon.Instance.Gravity : flyer.Gravity; }
			set { if (isWalking) KerbalIvaAddon.Instance.Gravity = value; else flyer.SetGravity(value); }
		}

		public override bool IsAtLadder
		{
			get
			{
				if (!isWalking) return base.IsAtLadder;
				KerbalIvaController kerbal = KerbalIvaAddon.Instance == null ? null : KerbalIvaAddon.Instance.KerbalIva;
				return kerbal != null && HasGravity && (kerbal.IsOnLadder || (kerbal.KerbalCollisionTracker != null && kerbal.KerbalCollisionTracker.RailColliderCount > 0));
			}
		}

		public override Room RoomOf(Part part) { return part == null ? null : Room.Of(part.internalModel); }

		// Whoever is already up, or in that part, or anyone aboard
		static ProtoCrewMember Walker(Part part)
		{
			if (CameraManager.Instance.currentCameraMode == CameraManager.CameraMode.IVA && KerbalIvaAddon.Instance != null && KerbalIvaAddon.Instance.ActiveKerbal != null) return KerbalIvaAddon.Instance.ActiveKerbal;
			foreach (ProtoCrewMember crew in part.protoModuleCrew) if (CanWalk(crew)) return crew;
			foreach (ProtoCrewMember crew in part.vessel.GetVesselCrew()) if (CanWalk(crew)) return crew;
			return null;
		}

		static bool CanWalk(ProtoCrewMember crew) { return crew.KerbalRef != null && crew.seat != null && crew.KerbalRef.state == Kerbal.States.ALIVE; }

		void OpenCabins(Vessel vessel)
		{
			if (isWalking) { FreeIva.FreeIva.EnableInternals(); return; }
			foreach (Part part in vessel.parts)
			{
				if (part.internalModel == null)
				{
					part.CreateInternalModel();
					if (part.internalModel == null) continue;
					part.internalModel.Initialize(part);
					part.internalModel.SpawnCrew();
					opened.Add(part);
				}
				part.internalModel.gameObject.SetActive(true);
				part.internalModel.SetVisible(true);
			}
		}

		// FreeIva reads the keys itself, so typing in the search box would walk the kerbal around
		void Filter(ref KerbalIvaAddon.IVAInput keys)
		{
			if (isTyping) return;
			input(ref keys);
			keys.Buckle = keys.Unbuckle = keys.SwitchTo = false;
		}

		public override bool CanSettleIn { get { return flyer != null && !flyer.HasMoved; } }

		public override void Update(bool isTyping)
		{
			this.isTyping = isTyping;
			if (flyer != null) flyer.IsTyping = isTyping;
			if (isWalking) Camera.eventMask = 0; // clicks shouldn't press cockpit buttons now
		}

		public override void GoTo(Room room)
		{
			Vector3 position, forward, up;
			Entrance(room, out position, out forward);
			up = room.Root.rotation * room.UpAt(position);
			position = room.Root.TransformPoint(position);
			forward = room.Root.rotation * forward;
			if (!isWalking) { flyer.Go(position, forward, up); flyer.SetUp(up, room); return; }
			KerbalIvaController kerbal = KerbalIvaAddon.Instance.KerbalIva;
			kerbal.transform.position = position;
			kerbal.KerbalRigidbody.position = position;
			kerbal.KerbalRigidbody.velocity = Vector3.zero;
			FreeIva.FreeIva.SetCurrentPart(room.Model);
			Ring.Hold(kerbal, room);
			kerbal.SetCameraOrientation(Quaternion.LookRotation(forward, up));
		}

		public override void Leave(List<Room> rooms, bool hasChanged)
		{
			if (input != null) KerbalIvaAddon.GetInput = input;
			if (isWalking && Camera != null) Camera.eventMask = eventMask;
			if (flyer != null) Object.Destroy(flyer.gameObject);
			if (isWalking) return;
			foreach (Room room in rooms) if (room.Model != null && !opened.Contains(room.Part)) room.Model.SetVisible(false);
			foreach (Part part in opened) if (part != null) { part.DespawnIVA(); part.internalModel = null; }
		}
	}
}
