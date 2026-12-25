using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// The OPT cockpit has a pair of doors in its floor that say STORAGE, with nothing below them. This builds the room that
	// was missing, inside the ship's own hull, and makes the doors open. The measurements and what's in it are in Hold.cfg.
	public static class Hold
	{
		const int Kerbals = 16;

		// How high everything is, in the cabin's own space
		public const float Doors = -0.177f, DoorThick = 0.02f, Drop = 0.008f; // the doors, and how far they sink before they slide
		public const float Top = -0.124f, Ceiling = -0.305f, Shelf = -0.80f, Floor = -1.19f;
		const float Corner = -0.42f, Wide = 1.0f, Narrow = 0.62f, CeilingWide = 0.86f, Front = -0.72f, Back = 1.55f, Lockers = 0.70f;

		static ConfigNode ConfigFor(string interior)
		{
			foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("FREEBUILDIVA_HOLD")) if (node.GetValue("interior") == interior) return node;
			return null;
		}

		public static bool IsIn(InternalModel model) { return model != null && ConfigFor(model.internalName) != null; }

		public static void Install(Room room)
		{
			ConfigNode node = ConfigFor(room.Model.internalName);
			if (node == null || room.Annex.HasValue) return;
			try
			{
				System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
				Build(room, node);
				Debug.Log("[FreeBuildIVA] storage room under " + room.Model.internalName + " built in " + watch.ElapsedMilliseconds + " ms");
			}
			catch (Exception error) { Debug.LogError("[FreeBuildIVA] couldn't build the storage room: " + error); }
		}

		static void Build(Room room, ConfigNode node)
		{
			// the doors, as they are in the model
			MeshRenderer floor = null;
			List<Vector2> outline = null;
			foreach (MeshRenderer renderer in room.WallRenderers())
			{
				if (renderer.name != node.GetValue("floor")) continue;
				floor = renderer;
				List<Vector2> points = new List<Vector2>();
				Matrix4x4 matrix = room.Root.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
				foreach (Vector3 vertex in renderer.GetComponent<MeshFilter>().sharedMesh.vertices)
				{
					Vector3 at = matrix.MultiplyPoint3x4(vertex);
					if (Mathf.Abs(at.y - Doors) < 0.002f && Mathf.Abs(at.x) < 0.45f && at.z > -0.2f && at.z < 0.55f) points.Add(new Vector2(at.x, at.z));
				}
				outline = Outlines.Hull(points);
			}
			if (outline == null || outline.Count < 8) return; // another version of this cabin

			List<Vector2> seam = new List<Vector2>();
			foreach (string text in node.GetValues("seam"))
			{
				string[] parts = text.Split(',');
				seam.Add(new Vector2(float.Parse(parts[0], CultureInfo.InvariantCulture), float.Parse(parts[1], CultureInfo.InvariantCulture)));
			}

			GameObject hold = new GameObject("InteriorBuilder hold") { layer = Kerbals };
			hold.transform.SetParent(room.Root, false);
			hold.AddComponent<PieceTag>();
			Transform left = MakeDoor(room, floor, outline, seam, true, hold.transform), right = MakeDoor(room, floor, outline, seam, false, hold.transform);
			room.Cuts.Add(Cover.Remove(room, Region.Prism(Outlines.Grow(outline, 0.0005f), Doors - 0.002f, Doors + 0.002f)));
			foreach (MeshCollider solid in Tree.Under<MeshCollider>(room.Root))
			{
				if (solid.gameObject.layer == Kerbals && !solid.isTrigger && !solid.convex && Tree.Above<InternalProp>(solid.transform) == null && !solid.transform.IsChildOf(hold.transform)) Cover.Remove(room, Region.Prism(outline, -0.6f, 0.05f), solid);
			}

			MakeShell(hold.transform, outline);
			// the black shell around the cabin that keeps you from seeing through gaps runs right through here
			Bounds inside = new Bounds();
			inside.SetMinMax(new Vector3(-Wide, Floor, Front), new Vector3(Lockers, Ceiling, Back));
			foreach (MeshRenderer mask in room.Fixed())
			{
				Cover.Remove(room, Region.Of(inside), mask);
				if (mask != floor) Cover.Remove(room, Region.Prism(outline, Ceiling - 0.01f, Doors - 0.03f), mask);
			}
			List<Light> lamps = MakeLights(room, hold.transform);
			room.Annex = inside;
			HoldLift lift = HoldLift.Make(room, hold.transform, outline, left, right);
			lift.Lamps = lamps;

			int number = 0;
			foreach (ConfigNode entry in node.GetNodes("PROP"))
			{
				string source = entry.GetValue("source");
				Vector3 at = Vector3.zero, turn = Vector3.zero;
				float scale = 1;
				bool isSolid = false, isButton = false;
				entry.TryGetValue("at", ref at);
				entry.TryGetValue("turn", ref turn);
				entry.TryGetValue("scale", ref scale);
				entry.TryGetValue("solid", ref isSolid);
				entry.TryGetValue("button", ref isButton);
				Item item = string.IsNullOrEmpty(source) ? null : room.AddFixture("hold:" + (entry.GetValue("id") ?? number.ToString()), source, at, Quaternion.Euler(turn), scale, isSolid);
				++number;
				if (item == null) continue; // something from a mod that isn't here: leave it out
				string label = entry.GetValue("label");
				if (!string.IsNullOrEmpty(label)) item.Label = label;
				float post = 0;
				if (entry.TryGetValue("post", ref post) && post > 0) AddPost(item, post);
				if (!isButton) continue;
				GameObject press = new GameObject("InteriorBuilder elevator button") { layer = 20 };
				press.transform.SetParent(item.Body, false);
				BoxCollider area = press.AddComponent<BoxCollider>();
				area.isTrigger = true;
				area.center = item.Bounds.center;
				area.size = item.Bounds.size + Vector3.one * 0.03f;
				press.AddComponent<ElevatorButton>().Ride = lift;
			}
		}

		// Puts it on a stick with a foot, down to the floor. They stay together when it's moved.
		static void AddPost(Item item, float length)
		{
			Solid shape = new Solid();
			shape.Post(Vector3.zero, 0.014f, length + 0.01f, 0);
			List<Vector2> foot = new List<Vector2>();
			for (int i = 0; i < 20; ++i)
			{
				float a = i * Mathf.PI / 10;
				foot.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.055f);
			}
			shape.Band(foot, 0, 0.012f, false, 1);
			shape.Plate(foot, 0.012f, true, 1);
			GameObject post = shape.Make("InteriorBuilder hold post", item.Room.Root, item.Body.gameObject.layer, Paints.Edge("white"), Paints.Edge("dark"));
			Bounds here = WallPatch.Transformed(item.Bounds, item.Room.Root.worldToLocalMatrix * item.Body.localToWorldMatrix);
			post.transform.localPosition = new Vector3(here.center.x, here.min.y - length, here.center.z);
			post.transform.SetParent(item.Body, true);
			Item.Measure(item.Body, new[] { item.Body }, out item.Bounds);
			BoxCollider solid = post.AddComponent<BoxCollider>();
			solid.center = new Vector3(0, length / 2, 0);
			solid.size = new Vector3(0.05f, length, 0.05f);
		}

		// One of the two doors: the real one from the model, cut along the painted seam, with a back and edges
		static Transform MakeDoor(Room room, MeshRenderer floor, List<Vector2> outline, List<Vector2> seam, bool isLeft, Transform parent)
		{
			GameObject door = new GameObject("InteriorBuilder hold door") { layer = Kerbals };
			door.transform.SetParent(parent, false);
			Solid back = new Solid();
			for (int i = 0; i + 1 < seam.Count; ++i)
			{
				// a strip of the door between two corners of the seam
				Vector2 a = seam[i], b = seam[i + 1];
				float lean = (b.x - a.x) / (b.y - a.y), side = isLeft ? 1 : -1;
				List<Vector2> part = Outlines.Clip(outline, new Vector2(0, -1), -a.y);
				if (part.Count > 2) part = Outlines.Clip(part, new Vector2(0, 1), b.y);
				if (part.Count > 2) part = Outlines.Clip(part, new Vector2(1, -lean) * side, (a.x - lean * a.y) * side);
				if (part.Count < 3) continue;
				GameObject face = Cover.Copy(room, floor, Region.Prism(part, Doors - 0.002f, Doors + 0.002f), "InteriorBuilder hold door face");
				if (face != null) face.transform.SetParent(door.transform, true);
				back.Plate(part, Doors - DoorThick, false, 0);
				back.Band(part, Doors - DoorThick, Doors - 0.0005f, false, 0);
			}
			back.Make("InteriorBuilder hold door back", door.transform, Kerbals, Paints.Edge("grey"));
			return door.transform;
		}

		static void MakeShell(Transform parent, List<Vector2> outline)
		{
			const int wall = 0, deck = 1, trim = 2, hazard = 3, dark = 4, glow = 5, rail = 6;
			Solid shell = new Solid();
			float long_ = Back - Front;
			Rect ceiling = new Rect(-CeilingWide, Front, CeilingWide + Lockers, long_);
			List<Vector2> hole = Outlines.Grow(outline, 0.008f);

			// left: a shelf with room for lockers below it. Right: a straight wall, for lockers from the floor to the ceiling.
			Along(shell, wall, Vector3.right, new Vector2(-Narrow, Floor), new Vector2(-Narrow, Shelf));
			Along(shell, deck, Vector3.up, new Vector2(-Narrow, Shelf), new Vector2(-Wide, Shelf));
			Along(shell, wall, Vector3.right, new Vector2(-Wide, Shelf), new Vector2(-Wide, Corner));
			Along(shell, wall, new Vector3(1, -1, 0), new Vector2(-Wide, Corner), new Vector2(-CeilingWide, Ceiling));
			Along(shell, wall, Vector3.left, new Vector2(Lockers, Floor), new Vector2(Lockers, Ceiling));
			Along(shell, deck, Vector3.up, new Vector2(-Narrow, Floor), new Vector2(Lockers, Floor));
			shell.Around(hole, ceiling, Ceiling, false, wall);
			foreach (float z in new[] { Front, Back })
			{
				Vector3 normal = new Vector3(0, 0, z == Front ? 1 : -1);
				shell.Face(wall, normal, new Vector3(-Narrow, Floor, z), new Vector3(Lockers, Floor, z), new Vector3(Lockers, Shelf, z), new Vector3(-Narrow, Shelf, z));
				shell.Face(wall, normal, new Vector3(-Wide, Shelf, z), new Vector3(Lockers, Shelf, z), new Vector3(Lockers, Ceiling, z), new Vector3(-CeilingWide, Ceiling, z), new Vector3(-Wide, Corner, z));
			}

			// up through the ceiling, with a slot for the doors to slide into
			const float slotLow = Doors - DoorThick - Drop - 0.006f, slotHigh = Doors - 0.0015f;
			shell.Band(hole, Ceiling, slotLow, true, hazard);
			Rect pocket = new Rect(-0.93f, -0.26f, 1.86f, 0.88f);
			shell.Around(hole, pocket, slotLow, true, dark);
			shell.Around(hole, pocket, slotHigh, false, dark);
			shell.Band(new List<Vector2> { new Vector2(pocket.xMin, pocket.yMin), new Vector2(pocket.xMax, pocket.yMin), new Vector2(pocket.xMax, pocket.yMax), new Vector2(pocket.xMin, pocket.yMax) }, slotLow, slotHigh, true, dark);

			MeshCollider solid = new GameObject("InteriorBuilder hold solid") { layer = Kerbals }.AddComponent<MeshCollider>();
			solid.transform.SetParent(parent, false);
			solid.sharedMesh = shell.ToMesh("InteriorBuilder hold solid");

			// from here on only looks. Where the lift comes down:
			List<Vector2> pad = Outlines.Grow(outline, 0.01f), padEdge = Outlines.Grow(outline, 0.075f);
			for (int i = 0; i < pad.Count; ++i)
			{
				int j = (i + 1) % pad.Count;
				shell.Face(hazard, Vector3.up, new Vector3(pad[i].x, Floor + 0.002f, pad[i].y), new Vector3(pad[j].x, Floor + 0.002f, pad[j].y), new Vector3(padEdge[j].x, Floor + 0.002f, padEdge[j].y), new Vector3(padEdge[i].x, Floor + 0.002f, padEdge[i].y));
			}
			// ribs, like the frames of the hull
			foreach (float z in new[] { Front + 0.04f, -0.36f, 0.70f, 1.13f, Back - 0.04f })
			{
				const float half = 0.03f, thick = 0.022f;
				shell.Box(new Vector3(-Wide, Shelf, z - half), new Vector3(-Wide + thick, Corner, z + half), trim);
				Vector2 low = new Vector2(-Wide, Corner), high = new Vector2(-CeilingWide, Ceiling), inward = new Vector2(1, -1).normalized * thick;
				Vector3 a = new Vector3(low.x + inward.x, low.y + inward.y, z - half), b = new Vector3(high.x + inward.x, high.y + inward.y, z - half), wide = Vector3.forward * half * 2;
				shell.Face(trim, new Vector3(1, -1, 0), a, b, b + wide, a + wide);
				foreach (float end in new[] { z - half, z + half }) shell.Face(trim, new Vector3(0, 0, end < z ? -1 : 1), new Vector3(low.x, low.y, end), new Vector3(high.x, high.y, end), new Vector3(b.x, b.y, end), new Vector3(a.x, a.y, end));
				shell.Box(new Vector3(-CeilingWide, Ceiling - thick, z - half), new Vector3(Lockers, Ceiling, z + half), trim);
			}
			// shelf edge, and a bar that keeps the cargo on the shelf
			shell.Box(new Vector3(-Narrow - 0.03f, Shelf - 0.03f, Front), new Vector3(-Narrow + 0.055f, Shelf + 0.012f, Back), trim);
			const float bar = -Narrow - 0.012f;
			shell.Box(new Vector3(bar - 0.009f, Shelf + 0.17f, Front), new Vector3(bar + 0.009f, Shelf + 0.188f, Back), rail);
			foreach (float z in new[] { -0.36f, 0.17f, 0.70f, 1.13f }) shell.Box(new Vector3(bar - 0.007f, Shelf, z - 0.007f), new Vector3(bar + 0.007f, Shelf + 0.17f, z + 0.007f), rail);
			foreach (float x in new[] { -0.52f, 0.46f }) foreach (float z in new[] { -0.45f, 0.915f }) shell.Box(new Vector3(x - 0.035f, Ceiling - 0.012f, z - 0.15f), new Vector3(x + 0.035f, Ceiling, z + 0.15f), glow);
			GameObject looks = shell.Make("InteriorBuilder hold shell", parent, Kerbals, Paints.Get("smooth"), Paints.Get("slate"), Paints.Edge("grey"), Paints.Get("hazard"), Paints.Edge("dark"), Paints.Glow, Paints.Edge("yellow"));
			looks.AddComponent<PieceTag>();
		}

		static void Along(Solid shell, int paint, Vector3 normal, Vector2 a, Vector2 b)
		{
			shell.Face(paint, normal, new Vector3(a.x, a.y, Front), new Vector3(b.x, b.y, Front), new Vector3(b.x, b.y, Back), new Vector3(a.x, a.y, Back));
		}

		static List<Light> MakeLights(Room room, Transform parent)
		{
			List<Light> lamps = new List<Light>();
			int mask = 1 << 16 | 1 << 20;
			foreach (Light other in room.Root.GetComponentsInChildren<Light>(true)) { mask = other.cullingMask; break; }
			foreach (Vector3 at in new[] { new Vector3(0, -0.55f, -0.18f), new Vector3(0, -0.5f, 0.95f) })
			{
				Light light = new GameObject("InteriorBuilder hold light") { layer = Kerbals }.AddComponent<Light>();
				light.transform.SetParent(parent, false);
				light.transform.localPosition = at;
				light.type = LightType.Point;
				light.range = 2.6f;
				light.intensity = 1.3f;
				light.enabled = false;
				lamps.Add(light);
				light.color = new Color(1, 0.985f, 0.95f);
				light.cullingMask = mask;
				light.shadows = LightShadows.None;
			}
			return lamps;
		}
	}

	// The doors in the floor and the lift below them
	public class HoldLift : Ride
	{
		const float Speed = 0.34f, SlideTime = 1.3f, Thick = 0.03f;
		const float Parked = 0.1f, Bottom = Hold.Top - (Hold.Floor + Thick); // how far below the cockpit's floor
		const float Slide = 0.445f;

		enum Goals { Shut, Up, Down }

		Transform left, right, plate;
		Collider lid, plateSolid;
		Bounds top; // the plate when it's all the way up
		Vector2 middle;
		Goals goal = Goals.Shut;
		float open, depth = Parked, idleSince;
		AudioSource sound;
		public List<Light> Lamps; // on while the hatch is open or someone's down there, so that nothing shines through the floor

		public static HoldLift Make(Room room, Transform parent, List<Vector2> outline, Transform left, Transform right)
		{
			GameObject holder = new GameObject("InteriorBuilder hold lift") { layer = Kerbals };
			holder.transform.SetParent(parent, false);
			HoldLift lift = holder.AddComponent<HoldLift>();
			lift.room = room;
			lift.left = left;
			lift.right = right;

			List<Vector2> shape = Outlines.Grow(outline, -0.006f), inner = Outlines.Grow(outline, -0.055f);
			lift.top = Outlines.Around(shape, Hold.Top - Thick, Hold.Top);
			lift.middle = new Vector2(lift.top.center.x, lift.top.center.z);
			Solid body = new Solid();
			body.Plate(inner, Hold.Top, true, 0);
			for (int i = 0; i < shape.Count; ++i)
			{
				int j = (i + 1) % shape.Count;
				body.Face(1, Vector3.up, new Vector3(shape[i].x, Hold.Top, shape[i].y), new Vector3(shape[j].x, Hold.Top, shape[j].y), new Vector3(inner[j].x, Hold.Top, inner[j].y), new Vector3(inner[i].x, Hold.Top, inner[i].y));
			}
			body.Band(shape, Hold.Top - Thick, Hold.Top, false, 2);
			body.Plate(shape, Hold.Top - Thick, false, 2);
			// it stands on a post that goes down through the floor
			body.Post(new Vector3(lift.middle.x, Hold.Top - Thick - Bottom, lift.middle.y), 0.045f, Bottom, 3);
			GameObject plate = body.Make("InteriorBuilder hold plate", holder.transform, Kerbals, Paints.Get("grip"), Paints.Get("hazard"), Paints.Edge("dark"), Paints.Edge("white"));
			lift.plate = plate.transform;
			Rigidbody mass = plate.AddComponent<Rigidbody>();
			mass.isKinematic = true;
			mass.useGravity = false;
			lift.plateSolid = Prism(plate.transform, shape, Hold.Top - Thick, Hold.Top);
			lift.lid = Prism(holder.transform, outline, Hold.Doors - 0.02f, Hold.Top); // as flat as the floor was before
			AudioClip clip = GameDatabase.Instance.GetAudioClip("FreeIva/Sounds/HatchOpen");
			if (clip != null)
			{
				lift.sound = holder.AddComponent<AudioSource>();
				lift.sound.clip = clip;
				lift.sound.playOnAwake = false;
				lift.sound.spatialBlend = 0;
				lift.sound.volume = GameSettings.SHIP_VOLUME * 0.6f;
			}
			lift.Show();
			return lift;
		}

		static Collider Prism(Transform parent, List<Vector2> shape, float low, float high)
		{
			Solid body = new Solid();
			body.Plate(shape, low, false, 0);
			body.Plate(shape, high, true, 0);
			body.Band(shape, low, high, false, 0);
			GameObject holder = new GameObject("InteriorBuilder solid") { layer = Kerbals };
			holder.transform.SetParent(parent, false);
			MeshCollider solid = holder.AddComponent<MeshCollider>();
			solid.convex = true;
			solid.sharedMesh = body.ToMesh("InteriorBuilder solid");
			return solid;
		}

		public bool IsShut { get { return open <= 0; } }
		public bool IsOpen { get { return open >= 1; } }
		public bool IsDown { get { return depth >= Bottom - 0.001f; } }
		public bool IsUp { get { return IsOpen && depth <= 0.001f; } }
		public float Depth { get { return depth; } }

		bool IsBelow { get { Vector3 at, look; return Eyes(out at, out look) && at.y < Hold.Ceiling + 0.05f; } }

		public override string Hint { get { return goal == Goals.Up ? "storage lift down" : goal == Goals.Down ? "storage lift up" : IsBelow ? "call the lift" : "open the storage hatch"; } }

		public override void Toggle()
		{
			Goals before = goal;
			goal = goal == Goals.Up ? Goals.Down : goal == Goals.Down ? Goals.Up : IsBelow ? Goals.Down : Goals.Up;
			idleSince = Time.time;
			if (before == Goals.Shut && goal == Goals.Up && sound != null) sound.Play();
		}

		protected override void Update()
		{
			base.Update();
			bool isLit = open > 0 || IsBelow;
			foreach (Light lamp in Lamps) if (lamp != null && lamp.enabled != isLit) lamp.enabled = isLit;
		}

		protected override bool IsNear(Vector3 at, Vector3 look)
		{
			float far = new Vector2(at.x - middle.x, at.z - middle.y).magnitude;
			if (at.y < Hold.Ceiling + 0.1f) return room.Annex.HasValue && room.Annex.Value.SqrDistance(at) < 0.02f && far < 1.1f;
			return at.y < Hold.Top + 0.9f && far < 0.95f;
		}

		void FixedUpdate()
		{
			// the lift may only pass the doors when they're wide open, and they only shut above it
			float wantedOpen = goal == Goals.Shut ? 0 : goal == Goals.Up || depth < Parked ? 1 : open > 0 && depth < Bottom ? 1 : open;
			float wantedDepth = goal == Goals.Down ? Bottom : goal == Goals.Up && IsOpen ? 0 : Mathf.Max(Parked, goal == Goals.Up ? Mathf.Min(depth, Bottom) : Parked);
			if (goal == Goals.Up && !IsOpen && depth > Parked) wantedDepth = depth; // wait below until the way is free
			if (goal == Goals.Shut && depth < Parked - 0.001f) wantedOpen = 1;

			bool changed = false;
			if (open != wantedOpen)
			{
				open = Mathf.MoveTowards(open, wantedOpen, Time.fixedDeltaTime / SlideTime);
				changed = true;
			}
			if (depth != wantedDepth)
			{
				float next = Mathf.MoveTowards(depth, wantedDepth, Speed * Time.fixedDeltaTime);
				Bounds here = top;
				here.center += Vector3.down * depth;
				// going up through the hole, a passenger has to be near the middle
				if (Carry(here, depth - next, 0.1f, next < depth && depth < 0.75f ? 0.13f : 0.24f)) { depth = next; changed = true; }
			}
			if (changed) { Show(); idleSince = Time.time; }
			else if (goal != Goals.Shut && Time.time - idleSince > 1) CloseBehind();
		}

		// Nobody leaves a hole in the floor: when the player has walked off, it shuts by itself
		void CloseBehind()
		{
			Vector3 at, look;
			Bounds here = top;
			here.center += Vector3.down * depth;
			bool isAway = !Eyes(out at, out look) || (at.y > Hold.Ceiling && new Vector2(at.x - middle.x, at.z - middle.y).magnitude > 1.15f);
			if (!isAway || HasRider(here, 0.05f)) { idleSince = Time.time - 1.01f; return; }
			if (Time.time - idleSince < 4) return;
			goal = Goals.Shut;
			if (sound != null) sound.Play();
		}

		void Show()
		{
			// down a little first, then to the sides
			float drop = Mathf.Clamp01(open / 0.12f) * Hold.Drop, slide = Mathf.SmoothStep(0, 1, Mathf.Clamp01((open - 0.12f) / 0.88f)) * Slide;
			left.localPosition = new Vector3(-slide, -drop, 0);
			right.localPosition = new Vector3(slide, -drop, 0);
			plate.localPosition = Vector3.down * depth;
			lid.enabled = open <= 0;
		}
	}
}
