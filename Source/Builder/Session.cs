using System;
using System.Collections;
using System.Collections.Generic;
using KSP.UI;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	public enum Tools { Place, Move, Turn }

	// One stretch of editing, from "Edit interior" to "Done"
	public class Session : MonoBehaviour
	{
		public const int PickLayer = 7;
		const string LockName = "InteriorBuilder";

		public static Session Current;

		public Tools Tool = Tools.Place;
		public bool Snap = true, Mirror;

		readonly List<Room> rooms = new List<Room>();
		readonly Dictionary<Collider, Item> picks = new Dictionary<Collider, Item>();
		readonly Dictionary<Collider, Room> surfaces = new Dictionary<Collider, Room>();
		readonly List<GameObject> pickObjects = new List<GameObject>();
		readonly List<Step> done = new List<Step>(), undone = new List<Step>();
		readonly HashSet<Room> changed = new HashSet<Room>();
		readonly HashSet<Renderer> seen = new HashSet<Renderer>(); // can be pointed at already
		List<Way> ways = new List<Way>();
		Way pointedWay;
		Room.HatchInfo pointedExit;
		Room pointedExitRoom;
		bool isPointingAtWall;
		float lookAgainUntil;

		static Icons icons;
		Panel panel;
		Marker marker, twinMarker;
		MirrorLine mirrorLine;
		Handles handles;
		Stage stage;
		Hand hand;
		Item hover, chosen;
		bool isRunning, isClosing, isTyping;
		float pressedAt;
		Vector2 pressedWhere;

		// What an undo puts back
		class Step
		{
			public readonly List<Item> Items = new List<Item>();
			public readonly List<Pose> Before = new List<Pose>(), After = new List<Pose>();
			public Way Way; // or a doorway that changed
			public int WayBefore, WayAfter;
			public int SideBefore = -1, SideAfter = -1; // and which side its door is on
			public Room ExitRoom; // or an exit that was taken out or put back
			public Room.HatchInfo Exit;
			public bool IsSealed;
			public readonly List<Step> More = new List<Step>(); // everything a reset did
			public readonly List<Room> Rooms = new List<Room>();
			public readonly List<List<Change>> Lost = new List<List<Change>>(); // changes to things that aren't installed right now

			// whether it has a new place already
			public bool HasDevice(Device device) { for (int i = 0; i < Items.Count; ++i) if (Items[i].Device == device && !After[i].Gone) return true; return false; }

			public IEnumerable<Item> AllItems { get { foreach (Item item in Items) yield return item; foreach (Step step in More) foreach (Item item in step.AllItems) yield return item; } }

			public void Add(Item item, Pose before, Pose after)
			{
				Items.Add(item);
				Before.Add(before);
				After.Add(after);
			}
		}

		enum Fits { No, High, All }

		// What the player is carrying
		class Hand
		{
			public Entry Entry;
			public Item Item; // null for something new from the list
			public Pose Before;
			public Transform Body, Twin;
			public Bounds Bounds; // at its real size
			public Bounds OwnBounds; // in the body's own space, which may be scaled
			public Vector3 BaseScale;
			public Quaternion Turn; // on top of how things stand on that surface
			public float Scale = 1, Lift;
			public Room Room;
			public Pose Pose, TwinPose;
			public bool CanPlace, HasTwin;
			public Fits Fit; // whether a wall or ladder still finds its own size
			public bool IsSwapped; // it has another size or look now, so it's a new thing
			public Structure Shape { get { return Structure.Read(Entry.Source); } }
		}

		public bool IsHolding { get { return hand != null; } }
		public bool IsHoldingNew { get { return hand != null && hand.Item == null; } }
		public bool CanUndo { get { return done.Count > 0 || (hand != null && hand.Item != null); } }
		public bool CanRedo { get { return undone.Count > 0 && (hand == null || hand.Item == null); } }
		public Flyer Flyer { get { return stage == null ? null : stage.Flyer; } }
		public bool IsTypingNow { get { return panel != null && panel.IsTyping; } }
		Camera View { get { return stage == null ? null : stage.Camera; } }

		// ---- starting and stopping ----

		public static void Open(Part part)
		{
			if (Current != null || part == null) return;
			ModuleInteriorLayout module = ModuleInteriorLayout.On(part);
			if (module == null || module.InteriorName == null) return;
			if (Ring.IsFolded(part))
			{
				ScreenMessages.PostScreenMessage("Unfold it first, then there's an interior to edit", 4, ScreenMessageStyle.UPPER_CENTER);
				return;
			}
			if (HighLogic.LoadedSceneIsFlight && part.vessel != FlightGlobals.ActiveVessel)
			{
				ScreenMessages.PostScreenMessage("Switch to that ship first to edit its interior", 4, ScreenMessageStyle.UPPER_CENTER);
				return;
			}
			Settings.Load();
			if (HighLogic.LoadedSceneIsFlight) MouseKey.Free();
			Current = new GameObject("InteriorBuilder session").AddComponent<Session>();
			Current.StartCoroutine(Current.Begin(part));
		}

		IEnumerator Begin(Part part)
		{
			// the shapes used for pointing at things mustn't push kerbals around
			for (int i = 0; i < 32; ++i) Physics.IgnoreLayerCollision(PickLayer, i, true);
			stage = HighLogic.LoadedSceneIsEditor ? (Stage)new HangarStage() : new FlightStage();
			InputLockManager.SetControlLock(stage.Locks, LockName);
			GameEvents.onGameSceneLoadRequested.Add(OnSceneChange);
			IEnumerator setup = stage.Enter(part, rooms);
			while (true)
			{
				bool more;
				try { more = setup.MoveNext(); }
				catch (Exception error) { Debug.LogError("[FreeBuildIVA] couldn't open the interior: " + error); Fail(); yield break; }
				if (!more) break;
				yield return setup.Current;
			}
			if (stage.Problem != null)
			{
				string problem = stage.Problem;
				Fail();
				ScreenMessages.PostScreenMessage(problem, 5, ScreenMessageStyle.UPPER_CENTER);
				yield break;
			}
			Quiet.Hush();
			HideGame();
			if (icons == null) icons = new Icons();
			panel = new Panel(this, icons);
			marker = new Marker();
			twinMarker = new Marker();
			mirrorLine = new MirrorLine();
			handles = new Handles();
			isRunning = true;

			// the rest can happen while the player looks around
			if (Boot.Instance != null) Boot.Instance.FillList(); else StartCoroutine(Catalog.Build());
			IEnumerator settling = stage.Settle();
			while (settling.MoveNext()) yield return null;
			ways = stage.FindWays(rooms);
			StartCoroutine(stage.Background());
			StartCoroutine(Watch());
			List<Room> waiting = new List<Room>(rooms);
			Room first = Room.Of(part.internalModel) ?? stage.RoomOf(part);
			if (first != null && waiting.Remove(first)) waiting.Insert(0, first);
			float frame = Time.realtimeSinceStartup;
			foreach (Room room in waiting)
			{
				while (room.PrepareNext()) { yield return null; frame = Time.realtimeSinceStartup; }
				foreach (Renderer renderer in room.Model.GetComponentsInChildren<Renderer>(false))
				{
					MakePick(renderer, room, null);
					if (Time.realtimeSinceStartup - frame > 0.01f) { yield return null; frame = Time.realtimeSinceStartup; }
				}
				foreach (Item item in room.Items) Own(item);
				foreach (GameObject ground in Domes.Ground(room.Model, room.Part))
				{
					ground.layer = PickLayer;
					pickObjects.Add(ground);
					surfaces[ground.GetComponent<Collider>()] = room;
					yield return null;
					frame = Time.realtimeSinceStartup;
				}
				room.IsReady = true;
				foreach (Way way in ways) if ((way.A == room || way.B == room) && way.A.IsReady && way.B.IsReady && way.State != Way.Closed) ShowWay(way);
				foreach (Room.HatchInfo exit in Exits(room)) if (PortAt(room, exit) != null) stage.ShowPort(exit, IsPortOpen(room, exit));
				if (room == first && stage.CanSettleIn) stage.GoTo(room); // now that it's known where the walls are
			}
		}

		// Walls come and go, by the player's hand or another mod's. Keep up with what's there to point at.
		IEnumerator Watch()
		{
			while (true)
			{
				yield return new WaitForSecondsRealtime(Time.unscaledTime < lookAgainUntil ? 0.25f : 1);
				foreach (Room room in rooms)
				{
					if (room.Model == null || !room.IsReady) continue;
					room.Recheck();
					if (Time.unscaledTime > lookAgainUntil + 1) continue;
					foreach (Renderer renderer in room.Model.GetComponentsInChildren<Renderer>(false)) if (!seen.Contains(renderer) && renderer.GetComponentInParent<PlacedTag>() == null) MakePick(renderer, room, null);
				}
				foreach (GameObject pick in pickObjects)
				{
					// some other mod changed the shape of a wall
					MeshCollider shape = pick == null ? null : pick.GetComponent<MeshCollider>();
					MeshFilter filter = shape == null ? null : pick.transform.parent.GetComponent<MeshFilter>();
					if (filter != null && filter.sharedMesh != null && filter.sharedMesh != shape.sharedMesh) shape.sharedMesh = filter.sharedMesh;
				}
			}
		}

		float hideAt;

		static void HideGame()
		{
			UIMasterController.Instance.HideUI();
			GameEvents.onHideUI.Fire();
		}

		void Fail()
		{
			InputLockManager.RemoveControlLock(LockName);
			try { stage.Leave(rooms, false); } catch (Exception error) { Debug.LogError("[FreeBuildIVA] " + error); }
			GameEvents.onGameSceneLoadRequested.Remove(OnSceneChange);
			Current = null;
			Destroy(gameObject);
		}

		void OnSceneChange(GameScenes scene) { Close(); }

		public void Close()
		{
			if (isClosing) return;
			isClosing = true;
			if (hand != null) PutBack();
			StopAllCoroutines();
			handles.Drop();
			foreach (GameObject pick in pickObjects) if (pick != null) Destroy(pick);
			panel.Destroy();
			marker.Destroy();
			twinMarker.Destroy();
			mirrorLine.Destroy();
			if (lamp != null) Destroy(lamp.gameObject);
			List<Device> gone = new List<Device>();
			foreach (Room room in rooms) foreach (Item item in room.Items) if (item.Gone && item.Device != null && !gone.Contains(item.Device)) gone.Add(item.Device);
			// things that were undone away can go for good now
			foreach (Room room in rooms)
			{
				for (int i = room.Items.Count - 1; i >= 0; --i)
				{
					Item item = room.Items[i];
					if (item.IsStock || !item.Gone) continue;
					room.Forget(item);
				}
			}
			bool hasChanged = changed.Count > 0;
			new GameObject("InteriorBuilder unlock").AddComponent<Unlock>();
			UIMasterController.Instance.ShowUI();
			GameEvents.onShowUI.Fire();
			GameEvents.onGameSceneLoadRequested.Remove(OnSceneChange);
			try { hasChanged |= stage.Fit(rooms, gone); } catch (Exception error) { Debug.LogError("[FreeBuildIVA] " + error); }
			foreach (Room room in rooms) { ModuleInteriorLayout module = ModuleInteriorLayout.On(room.Part); if (module != null) module.ShowDevices(); }
			try { stage.Leave(rooms, hasChanged); } catch (Exception error) { Debug.LogError("[FreeBuildIVA] " + error); }
			Current = null;
			Destroy(gameObject);
		}

		// The Esc that closes the editor shouldn't open the pause menu as well
		class Unlock : MonoBehaviour
		{
			int frames;

			void Update()
			{
				if (++frames < 3 || Input.GetKey(KeyCode.Escape)) return;
				if (Current == null) InputLockManager.RemoveControlLock(LockName);
				Destroy(gameObject);
			}
		}

		void OnDestroy()
		{
			if (Current != this) return;
			InputLockManager.RemoveControlLock(LockName);
			Current = null;
		}

		// ---- finding what's under the mouse ----

		void MakePick(Renderer renderer, Room room, Item item)
		{
			Mesh mesh = Item.MeshOf(renderer);
			seen.Add(renderer);
			if (mesh == null || mesh.vertexCount < 3 || !renderer.enabled || renderer.transform is RectTransform || Room.IsMask(renderer) || renderer.GetComponentInParent<Kerbal>() != null) return;
			GameObject holder = new GameObject("InteriorBuilder pick") { layer = PickLayer };
			holder.transform.SetParent(renderer.transform, false);
			Collider collider;
			if (mesh.isReadable && !(renderer is SkinnedMeshRenderer) && HasSurface(mesh))
			{
				MeshCollider exact = holder.AddComponent<MeshCollider>();
				exact.sharedMesh = mesh;
				collider = exact;
			}
			else
			{
				BoxCollider box = holder.AddComponent<BoxCollider>();
				box.center = mesh.bounds.center;
				box.size = mesh.bounds.size;
				collider = box;
			}
			pickObjects.Add(holder);
			surfaces[collider] = room;
			if (item != null) picks[collider] = item;
		}

		static bool HasSurface(Mesh mesh)
		{
			bool hasTriangles = false;
			for (int i = 0; i < mesh.subMeshCount; ++i) hasTriangles |= mesh.GetTopology(i) == MeshTopology.Triangles && mesh.GetIndexCount(i) >= 3;
			Vector3 size = mesh.bounds.size;
			return hasTriangles && (size.x > 1e-6f ? 1 : 0) + (size.y > 1e-6f ? 1 : 0) + (size.z > 1e-6f ? 1 : 0) >= 2;
		}

		void Own(Item item)
		{
			foreach (Collider collider in item.Body.GetComponentsInChildren<Collider>(true)) if (surfaces.ContainsKey(collider)) picks[collider] = item;
			foreach (Transform extra in item.Extras)
			{
				if (extra == null) continue;
				foreach (Collider collider in extra.GetComponentsInChildren<Collider>(true)) if (surfaces.ContainsKey(collider)) picks[collider] = item;
			}
		}

		void MakePicks(Item item)
		{
			foreach (Renderer renderer in item.Body.GetComponentsInChildren<Renderer>(true)) MakePick(renderer, item.Room, item);
		}

		bool Look(out RaycastHit hit)
		{
			Physics.SyncTransforms();
			return Physics.Raycast(View.ScreenPointToRay(Input.mousePosition), out hit, 80, 1 << PickLayer);
		}

		void ShowWay(Way way)
		{
			stage.Show(way);
			lookAgainUntil = Time.unscaledTime + 6;
			if (way.State == Way.NoWall) StartCoroutine(CheckWall(way));
		}

		// Some walls have to stay, for instance in the middle of a small hub
		IEnumerator CheckWall(Way way)
		{
			for (float until = Time.unscaledTime + 5; Time.unscaledTime < until && way.State == Way.NoWall;)
			{
				yield return new WaitForSecondsRealtime(0.3f);
				string problem = stage.ProblemAt(way);
				if (problem == null) continue;
				panel.Say("That wall can't come out: " + problem);
				way.State = Way.NoDoor;
				stage.Show(way);
				SaveWay(way);
				yield break;
			}
		}

		public List<Way> WaysOut(Room room)
		{
			List<Way> found = new List<Way>();
			if (room != null) foreach (Way way in ways) if (way.A == room || way.B == room) found.Add(way);
			return found;
		}

		public void SetWay(Way way, int state)
		{
			int before = way.State;
			if (state == Way.NoWall && !way.CanLoseWall) return;
			if (state == before || !way.A.IsReady || !way.B.IsReady) return;
			Step step = new Step { Way = way, WayBefore = way.Choice, WayAfter = state, SideBefore = way.DoorSide, SideAfter = way.DoorSide };
			way.IsAjar = false;
			way.State = state;
			ShowWay(way);
			Commit(step);
		}

		// Which cabin the door swings into
		public void SetDoorIn(Way way, Room room, bool isIn)
		{
			if (!way.A.IsReady || !way.B.IsReady || way.IsDoorIn(room) == isIn) return;
			int before = way.DoorSide, state = way.Choice;
			way.DoorSide = isIn == (room == way.A) ? 1 : 0;
			way.IsAjar = false;
			ShowWay(way);
			if (way.IsDoorIn(room) != isIn)
			{
				way.DoorSide = before;
				ShowWay(way);
				panel.Say("Only one side of this doorway has a door that opens");
				return;
			}
			Commit(new Step { Way = way, WayBefore = state, WayAfter = state, SideBefore = before, SideAfter = way.DoorSide });
		}

		// Hatches that don't lead to another cabin
		public List<Room.HatchInfo> Exits(Room room)
		{
			List<Room.HatchInfo> found = new List<Room.HatchInfo>();
			if (room == null) return found;
			foreach (Room.HatchInfo hatch in room.Hatches)
			{
				bool isWay = false;
				foreach (Way way in ways) isWay |= way.HatchA == hatch || way.HatchB == hatch;
				if (!isWay && !hatch.IsInner && hatch.Prop != null) found.Add(hatch);
			}
			return found;
		}

		readonly Dictionary<Room.HatchInfo, string> blockers = new Dictionary<Room.HatchInfo, string>();
		bool hasToldAboutBlocker;

		// The name of the part that blocks this way to another cabin, or null
		public string BlockerAt(Room room, Room.HatchInfo hatch)
		{
			string name;
			if (blockers.TryGetValue(hatch, out name)) return name;
			Part part = Passage.Blocker(room.Part, hatch.Node);
			name = part == null || part.partInfo == null ? null : part.partInfo.title;
			blockers.Add(hatch, name);
			if (name != null && !hasToldAboutBlocker)
			{
				hasToldAboutBlocker = true;
				panel.Say(name + " is blocked: " + (stage.IsHangar ? "set it to Passable in its menu" : "only the hangar can change that"));
			}
			return name;
		}

		public void SetExit(Room room, Room.HatchInfo hatch, bool isSealed)
		{
			if (!room.IsReady || (PortAt(room, hatch) != null ? IsPortOpen(room, hatch) : room.Sealed.Contains(hatch.Key)) == isSealed) return;
			ShowExit(room, hatch, isSealed);
			Commit(new Step { ExitRoom = room, Exit = hatch, IsSealed = isSealed });
		}

		// ---- doors to flexible docking ports: the tunnel in there isn't a cabin, so they're with the exits ----

		readonly Dictionary<Room.HatchInfo, string> ports = new Dictionary<Room.HatchInfo, string>();
		readonly JoinedView usual = new JoinedView();

		// The name of the flexible port behind this exit, or null
		public string PortAt(Room room, Room.HatchInfo hatch)
		{
			string name;
			if (ports.TryGetValue(hatch, out name)) return name;
			Part part = Passage.PortAt(room.Part, hatch.Node);
			name = part == null ? null : part.partInfo.title;
			ports.Add(hatch, name);
			return name;
		}

		// Whether its door is gone
		public bool IsPortOpen(Room room, Room.HatchInfo hatch)
		{
			int state;
			if (!room.Ways.TryGetValue(hatch.Key, out state)) state = hatch.Hatch == null ? Way.Closed : usual.Usual(hatch.Hatch, hatch.Hatch);
			return state != Way.Closed;
		}

		// For an exit "sealed" means that the hatch is gone and the wall is closed, for a port that the door is gone
		void ShowExit(Room room, Room.HatchInfo hatch, bool isSealed)
		{
			if (PortAt(room, hatch) != null)
			{
				room.Ways[hatch.Key] = isSealed ? Way.NoDoor : Way.Closed;
				stage.ShowPort(hatch, isSealed);
				lookAgainUntil = Time.unscaledTime + 1.5f;
				return;
			}
			room.Seal(hatch, isSealed);
			lookAgainUntil = Time.unscaledTime + 1.5f;
		}

		void SaveRoom(Room room)
		{
			changed.Add(room);
			ModuleInteriorLayout module = ModuleInteriorLayout.On(room.Part);
			if (module != null) module.Set(room.Write());
		}

		Room.HatchInfo ExitUnder(RaycastHit hit, out Room room)
		{
			if (!surfaces.TryGetValue(hit.collider, out room)) return null;
			foreach (Room.HatchInfo hatch in Exits(room)) if (!hatch.IsSealed && hit.collider.transform.IsChildOf(hatch.Prop)) return hatch;
			return null;
		}

		void SaveWay(Way way)
		{
			SaveRoom(way.A);
			SaveRoom(way.B);
		}

		// Whether the mouse is on a door, or on the wall around it
		Way WayUnder(RaycastHit hit, out bool isWall)
		{
			isWall = false;
			Room room;
			if (!surfaces.TryGetValue(hit.collider, out room)) return null;
			Vector3 at = room.Root.InverseTransformPoint(hit.point), normal = room.Root.InverseTransformDirection(hit.normal);
			foreach (Way way in ways)
			{
				if (way.A != room && way.B != room) continue;
				if (way.At(room).Prop != null && hit.collider.transform.IsChildOf(way.At(room).Prop)) return way.State != Way.Closed && !way.CanLoseWall ? null : way; // with the door gone there's nothing more to take out
			}
			foreach (Way way in ways)
			{
				if ((way.A != room && way.B != room) || way.State == Way.NoWall || !way.CanLoseWall || way.At(room).Prop == null) continue;
				Vector3 outward = way.Outward(room), from = at - room.Root.InverseTransformPoint(way.At(room).Prop.position);
				float deep = Vector3.Dot(from, outward);
				if (Vector3.Dot(normal, outward) > -0.7f || Mathf.Abs(deep) > 0.35f || (from - outward * deep).magnitude > 2.6f) continue;
				isWall = true;
				return way;
			}
			return null;
		}

		// A box around the door, or a slab over the end wall
		void Outline(Way way, Room room, bool isWall, Marker around, Color color)
		{
			Bounds bounds;
			Room.HatchInfo hatch = way.At(room);
			if (!isWall)
			{
				if (Item.Measure(hatch.Prop, new[] { hatch.Prop }, out bounds)) around.Show(hatch.Prop, bounds, color, View);
				return;
			}
			Vector3 outward = way.Outward(room), axis = Room.NearestAxis(outward), size = room.Bounds.size, center = room.Bounds.center, at = room.Root.InverseTransformPoint(hatch.Prop.position);
			for (int i = 0; i < 3; ++i) if (Mathf.Abs(axis[i]) > 0.5f) { size[i] = 0.08f; center[i] = at[i]; }
			around.Show(room.Root, new Bounds(center, size), color, View);
		}

		Item Under(RaycastHit hit)
		{
			Item item;
			return picks.TryGetValue(hit.collider, out item) && !item.Gone ? item : null;
		}

		// ---- every frame ----

		void Update()
		{
			if (!isRunning || isClosing) return;
			if (!stage.IsAlive) { Close(); return; }
			if (Time.unscaledTime > hideAt)
			{
				// the game brings its own screen back now and then
				hideAt = Time.unscaledTime + 0.5f;
				if (UIMasterController.Instance.IsUIShowing) HideGame();
			}
			stage.Update(panel.IsTyping);
			Flyer flyer = stage.Flyer;
			if (flyer == null) return;
			if (flyer.Problem != null) { panel.Say(flyer.Problem); flyer.Problem = null; }
			Walk(flyer);
		}

		// Doors, and what to do about falling, where FreeIva isn't there to take care of it
		void Walk(Flyer flyer)
		{
			Vector3 eye = View.transform.position;
			Room inside = null;
			Vector3 at = Vector3.zero;
			float outside = float.MaxValue;
			foreach (Room room in rooms)
			{
				if (room.Model == null) continue;
				Vector3 local = room.Root.InverseTransformPoint(eye);
				float distance = room.DistanceTo(local);
				if (distance == 0 && (inside == null || (inside.IsRing && !room.IsRing && room.IsCore))) { inside = room; at = local; }
				outside = Mathf.Min(outside, distance);
			}
			if (inside != null) flyer.SetUp(inside.Root.rotation * inside.UpAt(at), inside);
			if (flyer.Gravity && outside > 1.5f && rooms.Count > 0)
			{
				stage.GoTo(Nearest(eye));
				flyer.SetGravity(false);
				panel.Say("You fell out, so gravity is off now");
			}

			nearDoor = null;
			nearInner = null;
			foreach (Room room in rooms) if (room.IsBelow(eye)) return; // there are no doors down there
			float nearest = 1.7f;
			foreach (Way way in ways)
			{
				if (way.State != Way.Closed || !way.A.IsReady || !way.B.IsReady || way.HatchA.Prop == null) continue;
				Vector3 to = way.HatchA.Prop.position - eye;
				if (to.magnitude > nearest || Vector3.Angle(to, View.transform.forward) > 50) continue;
				nearest = to.magnitude;
				nearDoor = way;
			}
			foreach (Room room in rooms)
			{
				if (!room.IsReady) continue;
				foreach (Room.HatchInfo hatch in room.Hatches)
				{
					if (!hatch.IsInner || hatch.Prop == null || hatch.Door == null) continue;
					Vector3 to = hatch.Prop.position - eye;
					if (to.magnitude > nearest || Vector3.Angle(to, View.transform.forward) > 50) continue;
					nearest = to.magnitude;
					nearInner = hatch;
				}
			}
			if (nearInner != null) nearDoor = null;
			if ((nearDoor == null && nearInner == null) || panel.IsTyping || !Input.GetKeyDown(FreeIva.Settings.OpenHatchKey)) return;
			if (nearInner != null)
			{
				nearInner.IsAjar = !nearInner.IsAjar;
				if (!Swing.Move(nearInner, nearInner.IsAjar)) nearInner.Door.gameObject.SetActive(!nearInner.IsAjar);
				lookAgainUntil = Time.unscaledTime + 1;
				return;
			}
			nearDoor.IsAjar = !nearDoor.IsAjar;
			stage.Show(nearDoor);
			lookAgainUntil = Time.unscaledTime + 1;
		}

		Way nearDoor;
		Room.HatchInfo nearInner;
		public bool IsAtDoor { get { return nearDoor != null || nearInner != null; } }

		void LateUpdate()
		{
			if (!isRunning || isClosing) return;
			panel.Update();
			Vector2 mouse = Input.mousePosition;
			bool isOverPanel = panel.Contains(mouse), isLooking = Input.GetMouseButton(1);

			// Esc leaves the search box by itself, and that press shouldn't also close the editor
			bool wasTyping = isTyping;
			isTyping = panel.IsTyping;
			if (!isTyping && !wasTyping && ReadKeys()) return;

			if (hand != null) { IsOnMirrorLine(isOverPanel, isLooking); Carry(isOverPanel, isLooking); }
			else if (IsOnMirrorLine(isOverPanel, isLooking)) { }
			else if (Tool == Tools.Place) Reach(isOverPanel, isLooking);
			else Adjust(isOverPanel, isLooking);
			if (isClosing) return;
			ShowTexts();
		}

		// The line on the floor that shows where things are mirrored. The mouse can be on that instead of on something else.
		bool IsOnMirrorLine(bool isOverPanel, bool isLooking)
		{
			if (!Mirror) { mirrorLine.Hide(); return false; }
			Vector3 eye = View.transform.position;
			Room here = Nearest(eye);
			RaycastHit hit;
			bool canGrab = hand == null && !isOverPanel && !isLooking && !handles.IsBusy;
			RaycastHit? inTheWay = canGrab && Look(out hit) ? hit : (RaycastHit?)null;
			string word;
			bool isOn = mirrorLine.Update(here, here == null ? eye : here.Root.InverseTransformPoint(eye), View.ScreenPointToRay(Input.mousePosition), inTheWay, canGrab, Snap, out word);
			if (!isOn) return false;
			hover = null;
			pointedWay = null;
			pointedExit = null;
			marker.Hide();
			if (word != null) { isNamed = true; panel.ShowBubble(word); } else Unname();
			handles.Update();
			return true;
		}

		// Returns true if that ended the session
		bool ReadKeys()
		{
			bool control = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
			if (Input.GetKeyDown(KeyCode.Escape))
			{
				if (hand != null) PutBack();
				else if (chosen != null) Choose(null);
				else { Close(); return true; }
			}
			if (control && Input.GetKeyDown(KeyCode.Z)) { if (Input.GetKey(KeyCode.LeftShift)) Redo(); else Undo(); }
			if (control && Input.GetKeyDown(KeyCode.Y)) Redo();
			if (Input.GetKeyDown(KeyCode.Alpha1)) SetTool(Tools.Place);
			if (Input.GetKeyDown(KeyCode.Alpha2)) SetTool(Tools.Move);
			if (Input.GetKeyDown(KeyCode.Alpha3)) SetTool(Tools.Turn);
			if (Input.GetKeyDown(KeyCode.N)) ToggleSnap();
			if (Input.GetKeyDown(KeyCode.M)) ToggleMirror();
			if (Input.GetKeyDown(KeyCode.L)) ToggleLamp();
			if (Input.GetKeyDown(KeyCode.R)) Tip(false);
			if (Input.GetKeyDown(KeyCode.T)) Tip(true);
			if (Input.GetKeyDown(KeyCode.Delete)) RemoveChosen();
			return false;
		}

		// Empty hands: point at things
		void Reach(bool isOverPanel, bool isLooking)
		{
			hover = null;
			pointedWay = null;
			pointedExit = null;
			RaycastHit hit = new RaycastHit();
			bool isHit = !isOverPanel && !isLooking && Look(out hit);
			if (isHit) hover = Under(hit);
			if (isHit && hover == null)
			{
				Room room;
				pointedWay = WayUnder(hit, out isPointingAtWall);
				if (pointedWay != null && surfaces.TryGetValue(hit.collider, out room))
				{
					Outline(pointedWay, room, isPointingAtWall, marker, Marker.Hover);
					Room here = Nearest(View.transform.position);
					if (pointedWay.A == here || pointedWay.B == here) room = here; // both sides have a door, name it from this one
					isNamed = true;
					panel.ShowBubble((isPointingAtWall ? "Wall to " : pointedWay.State == Way.Closed ? "Door to " : "Doorway to ") + pointedWay.Other(room).Name + "   " + Ui.Faint("Del takes it out"));
					if (Input.GetMouseButtonDown(0)) panel.Say("Press Del to take it out, or use the Doorways box on the right");
					return;
				}
			}
			if (isHit && hover == null && (pointedExit = ExitUnder(hit, out pointedExitRoom)) != null)
			{
				Bounds bounds;
				if (Item.Measure(pointedExit.Prop, new[] { pointedExit.Prop }, out bounds)) marker.Show(pointedExit.Prop, bounds, Marker.Hover, View);
				isNamed = true;
				string port = PortAt(pointedExitRoom, pointedExit);
				panel.ShowBubble((port == null ? "Way outside" : (IsPortOpen(pointedExitRoom, pointedExit) ? "Doorway to " : "Door to ") + port) + (port != null && IsPortOpen(pointedExitRoom, pointedExit) ? "" : "   " + Ui.Faint("Del takes it out")));
				if (Input.GetMouseButtonDown(0)) panel.Say("Press Del to take it out, or use the Doorways box on the right");
				return;
			}
			if (hover == null)
			{
				marker.Hide();
				Unname();
				return;
			}
			marker.Show(hover.Body, hover.Bounds, Marker.Hover, View);
			Name(hover);
			if (!Input.GetMouseButtonDown(0)) return;
			panel.HideTip();
			if (IsAlt) TakeCopy(hover); else PickUp(hover);
		}

		// The name next to the mouse
		void Name(Item item)
		{
			isNamed = true;
			panel.ShowBubble(item.Label + (item.Device == null || item.Device.IsBuilt ? "" : "   " + Ui.Bright((item.Device.Done * 100).ToString("0") + "%")));
		}

		void Unname()
		{
			if (isNamed) panel.HideName();
			isNamed = false;
		}

		bool isNamed;

		static bool IsAlt { get { return Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt) || GameSettings.MODIFIER_KEY.GetKey(true); } }

		// ---- carrying something ----

		public void Take(Entry entry)
		{
			if (hand != null || entry == null) return;
			if (entry.IsDevice && !stage.IsHangar && !Cheats.IsInstant)
			{
				string problem = Building.Problem(stage.Vessel);
				if (problem != null) { panel.Say(problem); return; }
			}
			Choose(null);
			Tool = Tools.Place;
			GameObject body = Room.MakeBody(entry.Source, true, null, null);
			if (body == null) { panel.Say("Couldn't make that one, sorry"); return; }
			hand = new Hand { Entry = entry, Body = body.transform, BaseScale = body.transform.localScale, OwnBounds = entry.Bounds, Bounds = Catalog.Scaled(entry.Bounds, body.transform.localScale), Turn = entry.Upright };
			Structure shape = hand.Shape;
			if (shape != null && !shape.IsFlat && !shape.IsFlag && shape.Kind != Structure.Half) hand.Fit = Fits.High;
			panel.HideTip();
			pressedAt = Time.unscaledTime;
			pressedWhere = Input.mousePosition;
		}

		void TakeCopy(Item item)
		{
			Entry entry = Catalog.For(item);
			Quaternion turn = TurnOf(item, entry);
			float scale = item.Scale;
			Take(entry);
			if (hand == null) return;
			hand.Turn = turn;
			hand.Scale = scale;
			hand.Fit = Fits.No;
		}

		Quaternion TurnOf(Item item, Entry entry)
		{
			LevelFor(item);
			Pose now = item.Room.Leveled(item.Now);
			Vector3 normal = entry.Sticks ? now.Rotation * entry.Up : item.Room.Up;
			return Quaternion.Inverse(Facing(item.Room, normal, entry.Sticks)) * now.Rotation;
		}

		void PickUp(Item item)
		{
			Choose(null);
			Entry entry = Catalog.For(item);
			item.Claim();
			hand = new Hand { Entry = entry, Item = item, Before = item.Now, Body = item.Body, OwnBounds = item.Bounds, Bounds = Catalog.Scaled(item.Bounds, item.Body.lossyScale / item.Scale), Turn = TurnOf(item, entry), Scale = item.Scale, BaseScale = item.Body.localScale / item.Scale, Room = item.Room };
			hand.Pose = hand.Before;
			Solid(item, false);
			pressedAt = Time.unscaledTime;
			pressedWhere = Input.mousePosition;
		}

		// The thing in hand mustn't be in its own way
		void Solid(Item item, bool isSolid)
		{
			foreach (KeyValuePair<Collider, Item> pair in picks) if (pair.Value == item && pair.Key != null) pair.Key.enabled = isSolid;
		}

		void Carry(bool isOverPanel, bool isLooking)
		{
			marker.Hide();
			twinMarker.Hide();
			float wheel = isOverPanel ? 0 : Input.mouseScrollDelta.y;
			if (wheel != 0) { if (IsAlt) Lift(wheel > 0 ? 1 : -1); else Turn(wheel > 0 ? 1 : -1); }

			hand.CanPlace = false;
			if (!isLooking && !(isOverPanel && panel.IsOverList(Input.mousePosition)))
			{
				RaycastHit hit;
				if (Look(out hit)) Rest(hit);
				else
				{
					// nothing there: it floats in front of the player, but can't be let go
					Ray ray = View.ScreenPointToRay(Input.mousePosition);
					Room room = hand.Room ?? Nearest(View.transform.position);
					if (room != null)
					{
						hand.Room = room;
						Vector3 floating = ray.GetPoint(1.4f);
						room.Level = room.TurnTo(room.Root.InverseTransformPoint(floating));
						Quaternion rotation = Facing(room, room.Up, hand.Entry.Sticks) * hand.Turn;
						Vector3 at = room.ToLevel(floating) - rotation * (hand.Bounds.center * hand.Scale);
						hand.Pose = room.Placed(new Pose { Position = at, Rotation = rotation, Scale = hand.Scale });
						hand.HasTwin = false;
					}
				}
			}
			ShowHand();
			if (Input.GetMouseButtonUp(0) && Time.unscaledTime - pressedAt > 0.25f && ((Vector2)Input.mousePosition - pressedWhere).magnitude > 40) Let(isOverPanel); // dragged here
			else if (Input.GetMouseButtonDown(0) && Time.unscaledTime - pressedAt > 0.05f) Let(isOverPanel);
		}

		void Let(bool isOverPanel)
		{
			pressedAt = float.MinValue;
			if (isOverPanel)
			{
				if (panel.IsOverList(Input.mousePosition)) RemoveChosen();
				return;
			}
			if (hand.CanPlace) PutDown(IsAlt); else panel.Say("Point at a floor, wall or ceiling to put it down");
		}

		// Where canonical "up" and "front" end up on a surface facing this way, in the cabin's space
		static Quaternion Facing(Room room, Vector3 normal, bool sticks)
		{
			Vector3 up = room.Up, front = room.Front;
			float slope = Vector3.Dot(normal, up);
			if (sticks)
			{
				Vector3 top = up - normal * slope;
				if (top.sqrMagnitude < 0.05f) top = front - normal * Vector3.Dot(front, normal);
				return Quaternion.LookRotation(top, normal);
			}
			if (slope > 0.4f) return Quaternion.LookRotation(front, up);
			if (slope < -0.7f) return Quaternion.LookRotation(front, -up);
			return Quaternion.LookRotation(normal - up * slope, up);
		}

		void Rest(RaycastHit hit)
		{
			Room room;
			if (!surfaces.TryGetValue(hit.collider, out room) || room.Model == null) return;
			hand.Room = room;
			hit = PastLowThings(room, hit);
			room.Level = LevelAt(room, hit.point, hit.normal, IsLoose(hit.collider));
			Vector3 point = room.ToLevel(hit.point), normal = room.WayToLevel(hit.normal).normalized, up = room.Up;
			Vector3 axis = Room.NearestAxis(normal);
			if (Snap && Vector3.Angle(normal, axis) < 14) normal = axis;
			if (hand.Shape != null && !hand.Shape.IsFlag) { RestStructure(room, point, normal); return; }
			bool isBeside = hand.Entry.GoesBeside && Under(hit) != null && Mathf.Abs(Vector3.Dot(normal, up)) < 0.7f;
			bool sticks = hand.Entry.Sticks && !isBeside;
			// cabinets turn their back to a wall; seats keep facing forward, and so does anything next to other furniture
			bool isUpright = !sticks && (hand.Entry.IsSeat || Under(hit) != null) && Mathf.Abs(Vector3.Dot(normal, up)) < 0.7f;
			Quaternion rotation = Facing(room, isUpright ? up : normal, sticks) * hand.Turn;

			// which way it leans on the surface
			float slope = Vector3.Dot(normal, up);
			Vector3 away = sticks ? normal : slope > 0.4f ? up : slope < -0.7f ? -up : (normal - up * slope).normalized;
			if (Snap)
			{
				Vector3 grid = new Vector3(Round(point.x), Round(point.y), Round(point.z)), skip = Room.NearestAxis(away);
				for (int i = 0; i < 3; ++i) if (Mathf.Abs(skip[i]) < 0.5f) point[i] = grid[i];
			}
			Vector3 center = rotation * (hand.Bounds.center * hand.Scale);
			float reach = -Lowest(rotation, away);
			Vector3 position = point + away * (reach + hand.Lift + 0.002f) - (center - away * Vector3.Dot(center, away));

			// against a wall, don't sink into the floor
			if (!sticks && Mathf.Abs(slope) < 0.7f && slope <= 0.4f)
			{
				Vector3 middle = position + center;
				float half = Vector3.Dot(middle, up) - (Vector3.Dot(position, up) + Lowest(rotation, up));
				RaycastHit floor;
				if (Physics.Raycast(room.ToWorld(middle), room.WayToWorld(-up), out floor, hand.Entry.IsSeat || isBeside ? 3 : half, 1 << PickLayer)) position += up * (half - floor.distance + (hand.Entry.IsSeat ? hand.Lift : 0) + 0.002f);
			}

			hand.Pose = new Pose { Position = position, Rotation = rotation, Scale = hand.Scale };
			hand.CanPlace = true;
			hand.HasTwin = false;
			if (Mirror && hand.Item == null) MakeTwinPose(room, position + center);
			PlaceHand(room);
		}

		// The floor under a dome is full of pipes and ridges. Pointing at the side of one means the floor next to it: nothing hangs on a thing that low.
		RaycastHit PastLowThings(Room room, RaycastHit hit)
		{
			const float low = 0.22f;
			if (hit.collider.name != Domes.GroundName) return hit;
			Vector3 up = room.WayToWorld(room.Up).normalized;
			if (Mathf.Abs(Vector3.Dot(hit.normal, up)) > 0.7f) return hit;
			Vector3 off = Vector3.ProjectOnPlane(hit.normal, up).normalized;
			RaycastHit other;
			if (Physics.Raycast(hit.point + off * 0.08f + up * low, -off, out other, 0.3f, 1 << PickLayer)) return hit; // it goes on upwards: a wall
			if (!Physics.Raycast(hit.point + off * 0.03f + up * 0.05f, -up, out other, low + 0.1f, 1 << PickLayer) || Vector3.Dot(other.normal, up) < 0.7f) return hit;
			Room below;
			return surfaces.TryGetValue(other.collider, out below) && below == room ? other : hit;
		}

		// From how it would stand at the ring's lowest point to where it goes
		void PlaceHand(Room room)
		{
			hand.Pose = room.Placed(hand.Pose);
			if (hand.HasTwin) hand.TwinPose = room.Placed(hand.TwinPose);
		}

		// In a ring, things stand flat on the floor below them. That can be one long curve, or storeys that are flat.
		Quaternion LevelAt(Room room, Vector3 at, Vector3 normal, bool isFurniture)
		{
			if (!room.IsRing) return Quaternion.identity;
			Quaternion level = room.TurnTo(room.Root.InverseTransformPoint(at));
			if (!isFurniture && IsFloor(room, normal, ref level)) return level;
			Vector3 up = room.Root.rotation * (level * room.Up);
			float nearest = float.MaxValue;
			Vector3 floor = Vector3.zero;
			foreach (RaycastHit hit in Physics.RaycastAll(at + normal * 0.03f + up * 0.03f, -up, 4, 1 << PickLayer))
			{
				if (hit.distance >= nearest || !surfaces.ContainsKey(hit.collider) || IsLoose(hit.collider)) continue;
				nearest = hit.distance;
				floor = hit.normal;
			}
			if (nearest < float.MaxValue) IsFloor(room, floor, ref level);
			return level;
		}

		// Furniture, but not a floor or a wall the player put in
		bool IsLoose(Collider collider)
		{
			Item item;
			if (!picks.TryGetValue(collider, out item)) return false;
			Structure shape = item.Gone ? null : Structure.Read(item.Source);
			return shape == null || shape.IsLadder || shape.IsFlag;
		}

		static bool IsFloor(Room room, Vector3 normal, ref Quaternion level)
		{
			Vector3 down = -(Quaternion.Inverse(room.Root.rotation) * normal);
			down.z = 0;
			if (down.magnitude < 0.5f) return false;
			Quaternion flat = room.TurnTo(down);
			if (Quaternion.Angle(flat, level) > 15) return false;
			level = flat;
			return true;
		}

		void LevelFor(Item item)
		{
			Vector3 at = item.Room.Root.InverseTransformPoint(item.Center);
			item.Room.Level = LevelAt(item.Room, item.Center, item.Room.Root.rotation * item.Room.UpAt(at), true);
		}

		// Floors lie flat, walls and ladders stand up
		void RestStructure(Room room, Vector3 point, Vector3 normal)
		{
			Structure shape = hand.Shape;
			Vector3 up = room.Up;
			float slope = Vector3.Dot(normal, up);
			bool isOnWall = Mathf.Abs(slope) < 0.6f;
			Vector3 away = isOnWall ? (normal - up * slope).normalized : slope > 0 ? up : -up;
			Quaternion rotation = Facing(room, isOnWall ? away : up, false) * hand.Turn;
			if (Snap)
			{
				Vector3 skip = Room.NearestAxis(away);
				for (int i = 0; i < 3; ++i) if (Mathf.Abs(skip[i]) < 0.5f) point[i] = Round(point[i]);
			}
			Vector3 position = point;
			if (isOnWall)
			{
				position += away * (0.002f - Lowest(rotation, away));
				if (!shape.IsFlat) position -= up * shape.Long * 0.5f;
			}
			else position += away * 0.002f + (slope < 0 ? -up * (shape.IsFlat ? hand.Bounds.size.y : shape.Long) : Vector3.zero);
			Pose pose = new Pose { Position = position, Rotation = rotation, Scale = 1 };
			Item own = hand.Item;
			if (hand.Fit != Fits.No)
			{
				pose = FitTo(room, pose, ref shape, hand.Fit == Fits.All, own);
				Reshape(shape);
			}
			else if (!shape.IsFlat && isOnWall)
			{
				// not into the floor
				Vector3 middle = pose.Position + up * shape.Long * 0.5f + away * 0.05f;
				float floor = Free(room, middle, -up, own, 20);
				if (floor < shape.Long * 0.5f) pose.Position += up * (shape.Long * 0.5f - floor);
			}
			pose.Position += up * hand.Lift;
			hand.Pose = pose;
			hand.CanPlace = true;
			hand.HasTwin = false;
			if (Mirror && hand.Item == null) MakeTwinPose(room, pose.Position + pose.Rotation * hand.Bounds.center);
			PlaceHand(room);
		}

		// How far it is to the next wall, floor or ceiling, looking past the furniture
		float Free(Room room, Vector3 from, Vector3 way, Item self, float otherwise)
		{
			Physics.SyncTransforms();
			float nearest = otherwise;
			foreach (RaycastHit hit in Physics.RaycastAll(room.ToWorld(from), room.WayToWorld(way), otherwise, 1 << PickLayer))
			{
				if (hit.distance >= nearest || !surfaces.ContainsKey(hit.collider)) continue;
				Item item;
				if (picks.TryGetValue(hit.collider, out item) && (item == self || item.Gone || !Structure.Is(item.Source) || Structure.Read(item.Source).IsLadder || Structure.Read(item.Source).IsFlag)) continue;
				nearest = hit.distance;
			}
			return nearest;
		}

		// Never far out of the cabin, for instance through a window
		static float Inside(Room room, Vector3 from, Vector3 way)
		{
			float far = room.IsRing ? 5 : 12;
			Bounds bounds = room.PartOf(from);
			for (int i = 0; i < 3; ++i)
			{
				if (Mathf.Abs(way[i]) < 0.05f || (room.IsRing && i < 2)) continue;
				float to = ((way[i] > 0 ? bounds.max[i] : bounds.min[i]) - from[i]) / way[i];
				far = Mathf.Min(far, Mathf.Max(0.05f, to));
			}
			return far;
		}

		// Stretches something from floor to ceiling, or from wall to wall as well
		Pose FitTo(Room room, Pose pose, ref Structure shape, bool isAll, Item self)
		{
			Vector3 up = pose.Rotation * Vector3.up, right = pose.Rotation * Vector3.right, front = pose.Rotation * Vector3.forward;
			const float into = 0.01f; // so that no gap shows
			if (shape.IsFlat)
			{
				Vector3 center = pose.Position + up * 0.045f;
				float l = 0, r = 0, b = 0, f = 0;
				for (int i = -1; i <= 1; ++i)
				{
					Vector3 a = center + front * shape.Long * 0.3f * i, c = center + right * shape.Wide * 0.3f * i;
					l = Mathf.Max(l, Free(room, a, -right, self, Inside(room, a, -right)));
					r = Mathf.Max(r, Free(room, a, right, self, Inside(room, a, right)));
					b = Mathf.Max(b, Free(room, c, -front, self, Inside(room, c, -front)));
					f = Mathf.Max(f, Free(room, c, front, self, Inside(room, c, front)));
				}
				shape = shape.Sized(l + r + into * 2, f + b + into * 2);
				pose.Position += right * (r - l) / 2 + front * (f - b) / 2;
				return pose;
			}
			Vector3 probe = pose.Position + up * Mathf.Min(0.35f, shape.Long * 0.5f) + (shape.IsLadder ? front * 0.12f : Vector3.zero);
			float down = Free(room, probe, -up, self, Inside(room, probe, -up)), high = Free(room, probe, up, self, Inside(room, probe, up));
			float size = shape.Kind == Structure.Half ? shape.Long : down + high + (shape.IsLadder ? 0 : into);
			pose.Position += up * (Mathf.Min(0.35f, shape.Long * 0.5f) - down);
			float wide = shape.Wide;
			if (isAll && shape.IsWall)
			{
				float l = 0, r = 0;
				for (int i = 0; i < 5; ++i)
				{
					// cabins are often round: as wide as it gets
					Vector3 a = pose.Position + up * size * (0.08f + 0.21f * i);
					l = Mathf.Max(l, Free(room, a, -right, self, Inside(room, a, -right)));
					r = Mathf.Max(r, Free(room, a, right, self, Inside(room, a, right)));
				}
				wide = l + r + into * 2;
				pose.Position += right * (r - l) / 2;
			}
			shape = shape.Sized(wide, size);
			return pose;
		}

		// Another size or look for what's in hand
		void Reshape(Structure shape)
		{
			string source = shape.Source;
			if (source == hand.Entry.Source) return;
			GameObject body = Room.MakeBody(source, true, null, null);
			if (body == null) return;
			if (hand.Item != null && !hand.IsSwapped)
			{
				hand.IsSwapped = true;
				hand.Item.Body.gameObject.SetActive(false);
			}
			else if (hand.Body != null) Destroy(hand.Body.gameObject);
			if (hand.Twin != null) Destroy(hand.Twin.gameObject);
			hand.Twin = null;
			hand.Entry = Catalog.For(source);
			hand.Body = body.transform;
			hand.BaseScale = body.transform.localScale;
			hand.OwnBounds = hand.Bounds = hand.Entry.Bounds;
			hand.Scale = 1;
		}

		// The same for something that's already in place: it's swapped for a new one
		void Replace(Item old, Structure shape, Pose pose)
		{
			Pose before = old.Now;
			if (shape.Source == old.Source && (pose.Position - before.Position).sqrMagnitude < 1e-8f) return;
			Item item = old.Room.Add(shape.Source, null, false);
			if (item == null) { panel.Say("That didn't work, sorry"); return; }
			Choose(null);
			item.Put(pose);
			MakePicks(item);
			Pose oldGone = before, newGone = pose;
			oldGone.Gone = newGone.Gone = true;
			old.Put(oldGone);
			Step step = new Step();
			step.Add(old, before, oldGone);
			step.Add(item, newGone, pose);
			Commit(step);
			if (Tool != Tools.Place) Choose(item);
		}

		// What the size and look buttons work on
		public Structure ShapeInUse
		{
			get
			{
				Structure shape = hand != null ? hand.Shape : chosen != null ? Structure.Read(chosen.Source) : null;
				return shape == null || shape.IsFlag ? null : shape;
			}
		}

		public void Stretch(int wide, int high)
		{
			Structure shape = ShapeInUse;
			if (shape == null) return;
			if (wide != 0 && shape.IsLadder) { panel.Say("Ladders come in one width"); return; }
			float step = Snap ? 0.1f : 0.02f;
			shape = shape.Sized(shape.Wide + wide * step, shape.Long + high * step);
			if (hand != null) { hand.Fit = Fits.No; Reshape(shape); }
			else Replace(chosen, shape, chosen.Now);
		}

		public void FitToRoom()
		{
			Structure shape = ShapeInUse;
			if (shape == null) return;
			if (hand != null) { hand.Fit = Fits.All; panel.Say("It now reaches from wall to wall wherever you put it"); return; }
			LevelFor(chosen);
			Pose pose = FitTo(chosen.Room, chosen.Room.Leveled(chosen.Now), ref shape, true, chosen);
			Replace(chosen, shape, chosen.Room.Placed(pose));
		}

		public void NextLook()
		{
			Structure shape = ShapeInUse;
			if (shape == null) return;
			shape = shape.InLook(shape.Next());
			if (hand != null) Reshape(shape); else Replace(chosen, shape, chosen.Now);
		}

		static float Round(float x) { return Mathf.Round(x / Settings.SnapStep) * Settings.SnapStep; }

		float Lowest(Quaternion rotation, Vector3 along)
		{
			float lowest = float.MaxValue;
			for (int i = 0; i < 8; ++i)
			{
				Vector3 corner = hand.Bounds.center + Vector3.Scale(hand.Bounds.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
				lowest = Mathf.Min(lowest, Vector3.Dot(rotation * (corner * hand.Scale), along));
			}
			return lowest;
		}

		// The same thing on the other side of the cabin
		void MakeTwinPose(Room room, Vector3 middle)
		{
			Vector3 normal;
			float shift;
			MirrorLine.Plane(room, out normal, out shift);
			float across = Vector3.Dot(middle, normal) - shift;
			if (Mathf.Abs(across) < 0.04f) return;
			// Reflect it, and then flip its own left and right: a real chair can't be turned inside out, but its two sides are alike
			Vector3 own = Vector3.Cross(hand.Entry.Up, hand.Entry.Front).normalized;
			Quaternion r = hand.Pose.Rotation, turned = Quaternion.LookRotation(Vector3.Reflect(r * Vector3.Reflect(Vector3.forward, own), normal), Vector3.Reflect(r * Vector3.Reflect(Vector3.up, own), normal));
			Vector3 there = middle - normal * 2 * across;
			hand.TwinPose = new Pose { Position = there - turned * (hand.Bounds.center * hand.Scale), Rotation = turned, Scale = hand.Scale };
			hand.HasTwin = true;
		}

		void ShowHand()
		{
			if (hand.Room == null || hand.Room.Model == null) return;
			ShowAt(hand.Body, hand.Pose);
			marker.Show(hand.Body, hand.OwnBounds, hand.CanPlace ? Marker.Good : Marker.Bad, View);
			if (hand.HasTwin)
			{
				if (hand.Twin == null)
				{
					GameObject twin = Room.MakeBody(hand.Entry.Source, true, null, null);
					if (twin == null) { hand.HasTwin = false; return; }
					hand.Twin = twin.transform;
				}
				hand.Twin.gameObject.SetActive(true);
				ShowAt(hand.Twin, hand.TwinPose);
				twinMarker.Show(hand.Twin, hand.OwnBounds, Marker.Good, View);
			}
			else if (hand.Twin != null) hand.Twin.gameObject.SetActive(false);
		}

		void ShowAt(Transform body, Pose pose)
		{
			Transform root = hand.Room.Root;
			body.position = root.TransformPoint(pose.Position);
			body.rotation = root.rotation * pose.Rotation;
			body.localScale = hand.BaseScale * pose.Scale;
		}

		void PutDown(bool keep)
		{
			Step step = new Step();
			Item last = null;
			if (hand.Item != null && hand.Item.Room == hand.Room && !hand.IsSwapped)
			{
				Solid(hand.Item, true);
				hand.Item.Put(hand.Pose);
				step.Add(hand.Item, hand.Before, hand.Pose);
				last = hand.Item;
			}
			else
			{
				if (hand.Item != null)
				{
					// carried into another cabin: gone from the old one, new in this one
					if (!MayMove(hand.Item)) return;
					if (hand.Item.Kerbal != null) { panel.Say(hand.Item.Kerbal.name + " is sitting in it, so it has to stay in this cabin"); return; }
					Pose gone = hand.Before;
					gone.Gone = true;
					Solid(hand.Item, true);
					hand.Item.Put(gone);
					step.Add(hand.Item, hand.Before, gone);
				}
				last = AddNew(step, hand.Pose);
				if (hand.HasTwin) AddNew(step, hand.TwinPose);
			}
			hand.Entry.Tip = hand.Turn * Quaternion.LookRotation(hand.Entry.Front, hand.Entry.Up);

			Entry entry = hand.Entry;
			Quaternion turn = hand.Turn;
			float scale = hand.Scale, lift = hand.Lift;
			Fits fit = hand.Fit;
			DropGhosts();
			hand = null;
			if (step.Items.Count > 0) Commit(step);
			if (keep || (last == null && step.Items.Count == 0))
			{
				Take(entry);
				if (hand != null) { hand.Turn = turn; hand.Scale = scale; hand.Lift = lift; hand.Fit = fit; }
			}
		}

		Item AddNew(Step step, Pose pose)
		{
			SitSpot sit = hand.Item != null && hand.Item.Sit != null ? hand.Item.Sit : hand.Entry.Sit;
			Item item = hand.Room.Add(hand.Entry.Source, sit, false);
			if (item == null) { panel.Say("That one doesn't work here, sorry"); return null; }
			item.Put(pose);
			if (hand.Entry.IsDevice || Lamp.IsLamp(hand.Entry.Source)) item.Equip(hand.Item != null && hand.Item.Device != null && !step.HasDevice(hand.Item.Device) ? hand.Item.Device : Device.For(hand.Entry.Source, stage.IsHangar));
			MakePicks(item);
			if (sit != null && hand.Room.IsCore) panel.Say("Nobody can sit in the core, so this one is only for show");
			Pose gone = pose;
			gone.Gone = true;
			step.Add(item, gone, pose);
			return item;
		}

		void DropGhosts()
		{
			if ((hand.Item == null || hand.IsSwapped) && hand.Body != null) Destroy(hand.Body.gameObject);
			if (hand.Twin != null) Destroy(hand.Twin.gameObject);
			marker.Hide();
			twinMarker.Hide();
		}

		void PutBack()
		{
			if (hand.Item != null)
			{
				Solid(hand.Item, true);
				hand.Item.Put(hand.Before);
			}
			DropGhosts();
			hand = null;
		}

		// ---- the move and rotate tools ----

		void Adjust(bool isOverPanel, bool isLooking)
		{
			hover = null;
			bool isBusy = handles.IsBusy;
			RaycastHit hit;
			if (!isOverPanel && !isLooking && !isBusy && Look(out hit)) hover = Under(hit);
			if (hover != null && hover != chosen) { marker.Show(hover.Body, hover.Bounds, Marker.Hover, View); Name(hover); }
			else { marker.Hide(); Unname(); }
			if (chosen != null) twinMarker.Show(chosen.Body, chosen.Bounds, Marker.Chosen, View); else twinMarker.Hide();
			if (Input.GetMouseButtonDown(0) && !isOverPanel && !isBusy) Choose(hover);
			if (chosen != null) Nudge();
			handles.Update();
		}

		void Choose(Item item)
		{
			if (item == chosen && item != null) return;
			chosen = item;
			handles.Drop();
			twinMarker.Hide();
			if (item == null) return;
			Pose before = item.Now;
			item.Claim();
			handles.Hold(item, Tool, Snap, View, () => before = item.Now, () =>
			{
				Pose after = item.Now;
				if ((after.Position - before.Position).sqrMagnitude < 1e-8f && Quaternion.Angle(after.Rotation, before.Rotation) < 0.02f) return;
				Step step = new Step();
				step.Add(item, before, after);
				Commit(step);
				before = after;
			});
		}

		void Nudge()
		{
			Vector3 way = Vector3.zero;
			if (Input.GetKeyDown(KeyCode.LeftArrow)) way = -View.transform.right;
			if (Input.GetKeyDown(KeyCode.RightArrow)) way = View.transform.right;
			if (Input.GetKeyDown(KeyCode.UpArrow)) way = IsAlt ? View.transform.up : View.transform.forward;
			if (Input.GetKeyDown(KeyCode.DownArrow)) way = IsAlt ? -View.transform.up : -View.transform.forward;
			if (way == Vector3.zero) return;
			Room room = chosen.Room;
			LevelFor(chosen);
			Vector3 local = room.Level * Room.NearestAxis(room.WayToLevel(way));
			Change(pose => { pose.Position += local * (Snap ? Settings.SnapStep : 0.01f); return pose; });
		}

		// One change to whatever is selected, as its own undo step
		void Change(Func<Pose, Pose> how)
		{
			if (chosen == null) return;
			Pose before = chosen.Now, after = how(before);
			chosen.Put(after);
			Step step = new Step();
			step.Add(chosen, before, after);
			Commit(step);
			handles.Follow();
		}

		Pose Spun(Pose pose, Quaternion spin)
		{
			Vector3 center = chosen.Bounds.center, scale = chosen.Body.lossyScale, middle = pose.Position + pose.Rotation * Vector3.Scale(center, scale);
			pose.Rotation = spin * pose.Rotation;
			pose.Position = middle - pose.Rotation * Vector3.Scale(center, scale);
			return pose;
		}

		// ---- buttons ----

		public void SetTool(Tools tool)
		{
			if (hand != null) return;
			if (Tool == tool) return;
			Item keep = chosen;
			Choose(null);
			Tool = tool;
			if (tool != Tools.Place) Choose(keep);
		}

		public bool HasGravity { get { return stage != null && View != null && stage.HasGravity; } }
		public void ToggleGravity() { stage.HasGravity = !stage.HasGravity; }

		public void ToggleSnap() { Snap = !Snap; handles.SetSnap(Snap); }
		public void ToggleMirror() { Mirror = !Mirror; }

		// Goes along with the player and is gone when they're done
		public void ToggleLamp()
		{
			if (lamp != null) { Destroy(lamp.gameObject); lamp = null; return; }
			lamp = new GameObject("InteriorBuilder lamp").AddComponent<Light>();
			lamp.transform.SetParent(View.transform, false);
			lamp.transform.localPosition = new Vector3(0, 0.15f, 0);
			lamp.type = LightType.Point;
			lamp.range = 9;
			lamp.intensity = 1.1f;
			lamp.color = new Color(1, 0.98f, 0.94f);
			lamp.shadows = LightShadows.None;
			lamp.cullingMask = 1 << 16 | 1 << 20;
		}

		Light lamp;
		public bool HasLamp { get { return lamp != null; } }

		public void Turn(int way)
		{
			float step = Snap ? Settings.TurnStep : 3;
			if (hand != null) hand.Turn = Quaternion.AngleAxis(way * step, Vector3.up) * hand.Turn;
			else if (chosen != null) { LevelFor(chosen); Change(pose => Spun(pose, Quaternion.AngleAxis(way * step, chosen.Room.Level * chosen.Room.Up))); }
		}

		public void Tip(bool sideways)
		{
			Vector3 axis = sideways ? Vector3.forward : Vector3.right;
			if (hand != null) hand.Turn = Quaternion.AngleAxis(90, axis) * hand.Turn;
			else if (chosen != null) { LevelFor(chosen); Change(pose => Spun(pose, Quaternion.AngleAxis(90, chosen.Room.Level * (sideways ? chosen.Room.Front : Vector3.Cross(chosen.Room.Up, chosen.Room.Front))))); }
		}

		public void Lift(int way)
		{
			float step = Snap ? Settings.SnapStep / 2 : 0.005f;
			if (hand != null) hand.Lift = Mathf.Clamp(hand.Lift + way * step, -0.5f, 3);
			else if (chosen != null) { LevelFor(chosen); Change(pose => { pose.Position += chosen.Room.Level * chosen.Room.Up * way * step; return pose; }); }
		}

		public void Resize(int way)
		{
			if (ShapeInUse != null) { Stretch(way, way); return; }
			if ((hand != null && hand.Entry.IsDevice) || (hand == null && chosen != null && chosen.Device != null && !Lamp.IsSwitch(chosen.Device))) { panel.Say("That comes in one size"); return; }
			float times = way > 0 ? 1.1f : 1 / 1.1f;
			if (hand != null) hand.Scale = Tidy(hand.Scale * times);
			else if (chosen != null) Change(pose => { pose.Scale = Tidy(pose.Scale * times); return pose; });
		}

		static float Tidy(float scale)
		{
			scale = Mathf.Clamp(scale, 0.25f, 4);
			return Mathf.Abs(scale - 1) < 0.02f ? 1 : scale;
		}

		public void CopyChosen()
		{
			if (chosen != null) TakeCopy(chosen);
			else if (hand != null) panel.Say("Put it down first. Hold Alt while clicking to keep a copy in hand.");
		}

		public void RemoveChosen()
		{
			if (hand == null && chosen == null && hover == null && pointedExit != null) { SetExit(pointedExitRoom, pointedExit, true); return; }
			if (hand == null && chosen == null && hover == null && pointedWay != null)
			{
				// first the door, then the wall around it
				SetWay(pointedWay, isPointingAtWall || pointedWay.State != Way.Closed ? Way.NoWall : Way.NoDoor);
				return;
			}
			Item item = hand != null ? hand.Item : chosen ?? hover;
			if (hand != null && item == null) { DropGhosts(); hand = null; return; } // it was never placed
			if (item == null) return;
			if (item.Kerbal != null)
			{
				panel.Say(stage.IsPlayer(item.Kerbal) ? "That's " + item.Kerbal.name + "'s own seat. Sit down somewhere else first." : item.Kerbal.name + " is sitting there. Have them get up first.");
				return;
			}
			if (!MayGo(item)) return;
			Pose before = hand != null ? hand.Before : item.Now;
			if (hand != null) PutBack();
			Choose(null);
			Pose after = before;
			after.Gone = true;
			item.Put(after);
			Step step = new Step();
			step.Add(item, before, after);
			Commit(step);
		}

		// Not with somebody in it
		bool MayMove(Item item)
		{
			if (stage.IsHangar || item.Device == null || !item.Device.IsBuilt) return true;
			if (item.Device.Real == null) item.Device.Real = Devices.Find(item.Room.Part, item.Device.Id);
			string who = ModuleCabinDevice.Occupied(item.Device.Real);
			if (who == null) return true;
			panel.Say(who);
			return false;
		}

		// What's in a tank has to go somewhere when the tank goes
		bool MayGo(Item item)
		{
			if (!MayMove(item)) return false;
			Part real = item.Device == null || stage.IsHangar ? null : item.Device.Real;
			if (real == null) return true;
			string rest = ModuleCabinDevice.WontFit(real);
			if (rest == null) return true;
			panel.Say("There's " + rest + " in it that fits nowhere else. Empty it first.");
			return false;
		}

		public void Tell(string text) { if (panel != null) panel.Say(text); }

		void Commit(Step step)
		{
			done.Add(step);
			undone.Clear();
			Save(step);
		}

		// While something is being moved, undo puts it back where it was. A copy stays in hand.
		void PutBackAndCopy()
		{
			Entry entry = hand.Entry;
			Quaternion turn = hand.Turn;
			float scale = hand.Scale, lift = hand.Lift, since = pressedAt;
			Fits fit = hand.Fit;
			Vector2 where = pressedWhere;
			PutBack();
			Take(entry);
			if (hand == null) return;
			hand.Turn = turn;
			hand.Scale = scale;
			hand.Lift = lift;
			hand.Fit = fit;
			pressedAt = since; // the mouse button may still be down from dragging it
			pressedWhere = where;
		}

		public void Undo()
		{
			if (!CanUndo) return;
			if (hand != null && hand.Item != null) { PutBackAndCopy(); return; }
			Choose(null);
			Step step = done[done.Count - 1];
			for (int i = 0; i < step.Items.Count; ++i)
			{
				if (step.Before[i].Gone && !step.After[i].Gone && step.Items[i].Kerbal != null) { panel.Say(step.Items[i].Kerbal.name + " is sitting there now"); return; }
			}
			done.RemoveAt(done.Count - 1);
			undone.Add(step);
			Replay(step, true);
			Save(step);
		}

		public void Redo()
		{
			if (!CanRedo) return;
			Choose(null);
			Step step = undone[undone.Count - 1];
			undone.RemoveAt(undone.Count - 1);
			done.Add(step);
			Replay(step, false);
			Save(step);
		}

		void Replay(Step step, bool isBack)
		{
			if (isBack) for (int i = step.Items.Count - 1; i >= 0; --i) step.Items[i].Put(step.Before[i]);
			else for (int i = 0; i < step.Items.Count; ++i) step.Items[i].Put(step.After[i]);
			if (step.Way != null)
			{
				step.Way.State = isBack ? step.WayBefore : step.WayAfter;
				step.Way.DoorSide = isBack ? step.SideBefore : step.SideAfter;
				ShowWay(step.Way);
			}
			if (step.Exit != null) ShowExit(step.ExitRoom, step.Exit, isBack ? !step.IsSealed : step.IsSealed);
			for (int i = 0; i < step.Rooms.Count; ++i) step.Rooms[i].Missing = isBack ? step.Lost[i] : new List<Change>();
			foreach (Step more in step.More) Replay(more, isBack);
		}

		// ---- starting over ----

		public Room Here { get { return View == null ? null : Nearest(View.transform.position); } }

		bool IsChanged(Room room, List<Way> ways, List<Room.HatchInfo> exits)
		{
			foreach (Item item in room.Items) if (item.IsStock ? item.Gone || item.HasMoved : !item.Gone) return true;
			foreach (Way way in ways) if (way.IsDecided) return true;
			foreach (Room.HatchInfo exit in exits) if (PortAt(room, exit) != null ? room.Ways.ContainsKey(exit.Key) : room.Sealed.Contains(exit.Key)) return true;
			return room.Missing.Count > 0;
		}

		public bool HasChanges(bool wholeShip)
		{
			foreach (Room room in ToReset(wholeShip)) if (IsChanged(room, WaysOut(room), Exits(room))) return true;
			return false;
		}

		List<Room> ToReset(bool wholeShip)
		{
			List<Room> all = new List<Room>();
			if (wholeShip) { foreach (Room room in rooms) if (room.Model != null) all.Add(room); }
			else if (Here != null) all.Add(Here);
			return all;
		}

		// Puts a cabin, or all of them, back to how they came. One undo brings everything back.
		public void Reset(bool wholeShip)
		{
			if (hand != null) PutBack();
			Choose(null);
			List<Room> which = ToReset(wholeShip);
			foreach (Room room in which)
			{
				if (!room.IsReady) { panel.Say("Still getting ready, try again in a moment"); return; }
				foreach (Item item in room.Items)
				{
					if (item.IsStock || item.Gone || item.Kerbal == null) continue;
					panel.Say(item.Kerbal.name + " is sitting on a seat you added. Have them get up first.");
					return;
				}
				foreach (Item item in room.Items) if (!item.IsStock && !item.Gone && !MayGo(item)) return;
			}
			Step all = new Step();
			HashSet<Way> doneWays = new HashSet<Way>();
			foreach (Room room in which)
			{
				all.Rooms.Add(room);
				all.Lost.Add(room.Missing);
				room.Missing = new List<Change>();
				foreach (Item item in room.Items)
				{
					Pose before = item.Now, after = item.IsStock ? item.Home : before;
					after.Gone = !item.IsStock;
					if (item.IsStock ? !item.Gone && !item.HasMoved : item.Gone) continue;
					item.Put(after);
					all.Add(item, before, after);
				}
				foreach (Room.HatchInfo exit in Exits(room))
				{
					if (PortAt(room, exit) != null)
					{
						if (!room.Ways.ContainsKey(exit.Key)) continue;
						bool wasOpen = IsPortOpen(room, exit);
						room.Ways.Remove(exit.Key);
						bool isOpen = IsPortOpen(room, exit);
						stage.ShowPort(exit, isOpen);
						if (wasOpen != isOpen) all.More.Add(new Step { ExitRoom = room, Exit = exit, IsSealed = isOpen });
						continue;
					}
					if (!room.Sealed.Contains(exit.Key)) continue;
					ShowExit(room, exit, false);
					all.More.Add(new Step { ExitRoom = room, Exit = exit, IsSealed = false });
				}
				foreach (Way way in WaysOut(room))
				{
					if (!way.IsDecided || !doneWays.Add(way)) continue;
					all.More.Add(new Step { Way = way, WayBefore = way.Choice, WayAfter = -1, SideBefore = way.DoorSide, SideAfter = -1 });
					way.State = way.DoorSide = -1;
					way.IsAjar = false;
					ShowWay(way);
				}
			}
			Commit(all);
			panel.Say(wholeShip ? "The whole ship is back to how it came. Undo brings your work back." : "This cabin is back to how it came. Undo brings your work back.");
		}

		void Save(Step step)
		{
			foreach (Step more in step.More) Save(more);
			foreach (Room room in step.Rooms) { room.UpdateSeats(); SaveRoom(room); }
			if (step.Way != null) SaveWay(step.Way);
			if (step.Exit != null) SaveRoom(step.ExitRoom);
			foreach (Item item in step.Items)
			{
				Room room = item.Room;
				changed.Add(room);
				room.UpdateSeats();
				ModuleInteriorLayout module = ModuleInteriorLayout.On(room.Part);
				if (module != null) module.Set(room.Write());
			}
		}

		// ---- cabins ----

		Room Nearest(Vector3 point)
		{
			Room best = null;
			float nearest = float.MaxValue;
			foreach (Room room in rooms)
			{
				if (room.Model == null) continue;
				Vector3 local = room.Root.InverseTransformPoint(point);
				float distance = room.DistanceTo(local) + Vector3.Distance(local, room.Bounds.center) * 0.05f;
				if (distance < nearest) { nearest = distance; best = room; }
			}
			return best;
		}

		public void NextRoom(int way)
		{
			if (rooms.Count == 0) return;
			int now = rooms.IndexOf(Nearest(View.transform.position));
			stage.GoTo(rooms[((now + way) % rooms.Count + rooms.Count) % rooms.Count]);
		}

		void ShowTexts()
		{
			Room room = Nearest(View.transform.position);
			if (room != null)
			{
				panel.SetRoom(room.Name);
				int count = room.SeatCount;
				int holds = room.Part == null ? count : room.Part.CrewCapacity;
				panel.SetWays(room, WaysOut(room), Exits(room));
				panel.SetSeats(room.IsCore ? "People sit in the ring, not in here" : "Seats here: " + Ui.Bright(count.ToString()) + "   Crew: " + Ui.Bright(holds.ToString()));
			}

			Item item = hand != null ? hand.Item : chosen;
			if (hand != null) panel.SetCard(hand.Entry.Name, Details(hand.Entry, hand.Bounds.size * hand.Scale, hand.Scale));
			else if (item != null) panel.SetCard(item.Label, Details(Catalog.For(item), Vector3.Scale(item.Bounds.size, item.Body.lossyScale), item.Scale));
			else panel.SetCard(null, null);
			panel.SetDevice(hand != null ? About(hand.Entry, hand.Item) : item != null && item.Device != null ? About(Catalog.For(item), item) : null);
			panel.SetShape(ShapeInUse != null);

			if (hand != null) panel.SetHint("<b>Click</b> put down   <b>Wheel</b> turn   <b>Alt+Wheel</b> raise   <b>R / T</b> tip over   <b>Alt+Click</b> put down and keep one   <b>Del</b> remove   <b>Esc</b> cancel");
			else if (mirrorLine.IsHeld || mirrorLine.IsOver) panel.SetHint("<b>Drag</b> move the mirror line   <b>Drag an end</b> turn it   <b>Double-click</b> back to the middle");
			else if (Ride.InReach != null && Tool == Tools.Place) panel.SetHint("<b>" + FreeIva.Settings.OpenHatchKey + "</b> " + Ride.InReach.Hint + "   " + stage.MoveHint);
			else if (stage.IsAtLadder && Tool == Tools.Place) panel.SetHint("<b>" + FreeIva.Settings.UpKey.ToString().Replace("Left", "") + "</b> climb up   <b>" + FreeIva.Settings.DownKey.ToString().Replace("Left", "").Replace("Control", "Ctrl") + "</b> climb down   <b>" + FreeIva.Settings.JumpKey + "</b> let go   " + stage.MoveHint);
			else if (nearInner != null && Tool == Tools.Place) panel.SetHint("<b>F</b> " + (nearInner.IsAjar ? "close" : "open") + " the door   " + stage.MoveHint);
			else if (nearDoor != null && Tool == Tools.Place) panel.SetHint("<b>F</b> " + (nearDoor.IsAjar ? "close" : "open") + " the door   <b>Del</b> on a door or wall takes it out   " + stage.MoveHint);
			else if (Tool == Tools.Place) panel.SetHint("<b>Click</b> pick up   <b>Alt+Click</b> copy   <b>Del</b> remove   " + stage.MoveHint);
			else if (chosen == null) panel.SetHint("<b>Click</b> choose something to " + (Tool == Tools.Move ? "move" : "rotate") + "   " + stage.MoveHint);
			else panel.SetHint("<b>Drag</b> the " + (Tool == Tools.Move ? "arrows" : "rings") + "   <b>Arrow keys</b> nudge   <b>Del</b> remove   <b>Esc</b> let go   " + stage.MoveHint);
		}

		// What a working thing costs or takes to build, and what's in it
		string About(Entry entry, Item item)
		{
			if (!entry.IsDevice) return null;
			AvailablePart info = entry.Part;
			if (info == null) return null;
			string holds = DeviceParts.Summary(info);
			Device device = item == null ? null : item.Device;
			if (stage.IsHangar) return Ui.Funds(info.cost) + (holds == "" ? "" : "\n" + holds);
			if (device != null && device.IsBuilt) return holds == "" ? "Working" : holds;
			ModuleInteriorLayout module = item == null ? null : ModuleInteriorLayout.On(item.Room.Part);
			return Takes(info, device == null ? 0 : device.Done) + (module == null || module.Waiting == null ? "" : "\n" + Ui.Warn(module.Waiting));
		}

		// Counting everything aboard and every engineer takes a moment, so not every frame
		string takes;
		AvailablePart takesFor;
		float takesAgain;

		string Takes(AvailablePart info, double done)
		{
			if (info == takesFor && Time.unscaledTime < takesAgain) return takes;
			takesFor = info;
			takesAgain = Time.unscaledTime + 0.5f;
			if (Cheats.IsInstant) return takes = "Free, and there at once (Instabuild)";
			takes = done > 0 ? Ui.Bright((done * 100).ToString("0") + "% built") + "\n" : "";
			if (Cheats.IsPaidFor) takes += "Materials are free (Bankroll)\n";
			else foreach (Building.Material material in Building.Recipe)
			{
				double needed = Building.Needed(info, material) * (1 - done), aboard = Building.Aboard(stage.Vessel.rootPart, material.Resource);
				string line = DeviceParts.Amount(needed) + " " + material.Resource.displayName + "  " + (aboard < needed ? Ui.Warn(DeviceParts.Amount(aboard) + " aboard") : Ui.Faint(DeviceParts.Amount(aboard) + " aboard"));
				takes += line + "\n";
			}
			double productivity = Building.Productivity(stage.Vessel);
			takes += "Productivity " + productivity.ToString("0.##") + (productivity <= 0 ? "" : ", " + HowLong(Building.HoursFor(info) * (1 - done) / productivity));
			return takes;
		}

		// ---- for trying things out in flight ----

		public bool CanCheat { get { return !stage.IsHangar && Cheats.AreAllowed; } }

		public void ToggleInstant()
		{
			Cheats.IsInstant = !Cheats.IsInstant; // what's still being built is finished by ModuleInteriorLayout, a moment later
			takesAgain = 0;
			panel.Say(Cheats.IsInstant ? "Instabuild on: everything is free and finished at once" : "Instabuild off: building takes materials and time again");
		}

		public void ToggleBankroll()
		{
			Cheats.IsPaidFor = !Cheats.IsPaidFor;
			takesAgain = 0;
			panel.Say(Cheats.IsPaidFor ? "Bankroll on: materials are free, building still takes time" : "Bankroll off: building takes materials again");
		}

		static string HowLong(double hours)
		{
			if (hours < 1 / 60.0) return "under a minute";
			if (hours < 1) return (hours * 60).ToString("0") + " min";
			return hours < 48 ? hours.ToString("0.#") + " hours" : (hours / 24).ToString("0") + " days";
		}

		// For the list
		public string Price(Entry entry)
		{
			AvailablePart info = entry.Part;
			if (info == null) return "";
			string holds = DeviceParts.Summary(info), price = "";
			if (stage.IsHangar) price = Ui.Funds(info.cost);
			else if (Cheats.IsInstant || Cheats.IsPaidFor) price = "Free";
			else foreach (Building.Material material in Building.Recipe) price += (price == "" ? "" : ", ") + DeviceParts.Amount(Building.Needed(info, material)) + " " + material.Resource.displayName;
			return price + (holds == "" ? "" : "   " + holds);
		}

		static string Details(Entry entry, Vector3 size, float scale)
		{
			float[] sides = { Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z) };
			Array.Sort(sides);
			string text = (sides[2] * 100).ToString("0") + " x " + (sides[1] * 100).ToString("0") + " x " + (sides[0] * 100).ToString("0") + " cm";
			if (scale != 1) text += "  (" + (scale * 100).ToString("0") + "%)";
			return (entry.IsSeat ? "Kerbals can sit here" : string.IsNullOrEmpty(entry.Mod) ? "Came with the cabin" : entry.Mod) + "\n" + text;
		}
	}
}
