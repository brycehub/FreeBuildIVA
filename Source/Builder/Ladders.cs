using System;
using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Finds out what's a ladder, by its name or by its rungs, and lets kerbals climb it
	public static class Ladders
	{
		const int Kerbals = 16;
		const float Above = 0.5f; // how far it goes on above the top rung, so you can step off instead of dropping back

		public class Shape
		{
			public Bounds Bounds; // in the body's own space
			public int Up, Thin, Wide; // which axis is which
			public int Rungs; // 0: just something to hold on to, like a handrail or a single rung
			public float Step;
			public bool GoesOn; // reaches above its top, for stepping off
		}

		// Things that are called a ladder. Not everything with "rung" in it: some languages have words for that.
		public static bool IsNamed(string source, string label)
		{
			foreach (string text in new[] { source, label })
			{
				if (string.IsNullOrEmpty(text)) continue;
				if (text.IndexOf("ladder", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("Rung", StringComparison.Ordinal) >= 0 || text.IndexOf("_rung", StringComparison.OrdinalIgnoreCase) >= 0) return true;
			}
			if (!source.StartsWith("part:", StringComparison.Ordinal)) return false;
			AvailablePart part = PartLoader.getPartInfoByName(source.Substring(5));
			return part != null && part.partPrefab != null && part.partPrefab.FindModuleImplementing<RetractableLadder>() != null;
		}

		// Something to hold on to is there already
		public static bool HasGrip(GameObject body)
		{
			foreach (Collider collider in body.GetComponentsInChildren<Collider>(true)) if (collider.isTrigger && collider.CompareTag("Ladder")) return true;
			return false;
		}

		// Makes a placed object climbable if it's a ladder and isn't yet
		public static bool Equip(Room room, GameObject body, string source)
		{
			if (Structure.Is(source)) return false;
			bool isNamed = IsNamed(source, Names.OfSource(source));
			Shape shape = Find(body);
			if (!isNamed && (shape == null || shape.Rungs == 0) && HasGrip(body)) { Reach(room, body); return true; }
			if (shape == null)
			{
				if (!isNamed) return false;
				shape = new Shape();
				if (!Item.Measure(body.transform, new[] { body.transform }, out shape.Bounds)) return false;
				Sort(shape);
			}
			// a prop that's only shaped like a handle can be anything, like part of a head-up display
			if (!isNamed && shape.Rungs == 0 && source.StartsWith("prop:", StringComparison.Ordinal) && source.IndexOf("handle", StringComparison.OrdinalIgnoreCase) < 0 && source.IndexOf("handrail", StringComparison.OrdinalIgnoreCase) < 0) return false;
			shape.GoesOn = isNamed || shape.Rungs > 0;
			GameObject hold = MakeGrip(room, body, shape, Structure.LadderName);
			InternalProp prop = body.GetComponent<InternalProp>();
			if (room.IsLive && prop != null) Structure.Rig(prop);
			else if (room.IsLive) room.RigAlone(hold);
			return true;
		}

		// In its own space. Unity's "bounds" are empty for anything that's switched off.
		static bool SizeOf(Collider collider, out Bounds bounds)
		{
			BoxCollider box = collider as BoxCollider;
			CapsuleCollider capsule = collider as CapsuleCollider;
			SphereCollider sphere = collider as SphereCollider;
			MeshCollider mesh = collider as MeshCollider;
			bounds = new Bounds();
			if (box != null) bounds = new Bounds(box.center, box.size);
			else if (sphere != null) bounds = new Bounds(sphere.center, Vector3.one * sphere.radius * 2);
			else if (mesh != null && mesh.sharedMesh != null) bounds = mesh.sharedMesh.bounds;
			else if (capsule != null)
			{
				Vector3 size = Vector3.one * capsule.radius * 2;
				size[capsule.direction] = Mathf.Max(capsule.height, capsule.radius * 2);
				bounds = new Bounds(capsule.center, size);
			}
			else return false;
			return true;
		}

		static GameObject MakeGrip(Room room, GameObject body, Shape shape, string name)
		{
			GameObject hold = new GameObject(name) { layer = Kerbals, tag = "Ladder" };
			hold.transform.SetParent(body.transform, false);
			BoxCollider box = hold.AddComponent<BoxCollider>();
			box.isTrigger = true;
			Grip grip = hold.AddComponent<Grip>();
			grip.Shape = shape;
			grip.Room = room;
			return hold;
		}

		// Some props can be climbed already, but only if you press right up against a very thin line. Make that easier.
		static void Reach(Room room, GameObject body)
		{
			int number = 0;
			foreach (Collider own in body.GetComponentsInChildren<Collider>(true))
			{
				if (!own.isTrigger || !own.CompareTag("Ladder")) continue;
				Bounds bounds;
				if (!SizeOf(own, out bounds)) continue;
				Matrix4x4 matrix = body.transform.worldToLocalMatrix * own.transform.localToWorldMatrix;
				Shape shape = new Shape { Bounds = WallPatch.Transformed(bounds, matrix) };
				Sort(shape);
				string name = Structure.LadderName + " reach " + ++number;
				MakeGrip(room, body, shape, name);
				InternalProp prop = body.GetComponent<InternalProp>();
				if (room.IsLive && prop != null) Structure.Rig(prop, name);
			}
		}

		// A ladder that came with the cabin was moved or taken out: what you hold on to has to go along. FreeIva puts that
		// in as an object of its own when the ladder is part of a bigger model.
		public static void Follow(Item item)
		{
			bool isAway = item.Gone || item.HasMoved;
			if (item.Grips == null)
			{
				if (!isAway) return;
				item.Grips = new List<Collider>();
				if (item.Source == null || item.Body == null || item.Body.GetComponent<InternalProp>() != null || HasGrip(item.Body.gameObject) || (!IsNamed(item.Source, item.Label) && Find(item.Body.gameObject) == null)) return;
				Matrix4x4 toHome = Matrix4x4.TRS(item.Home.Position, item.Home.Rotation, item.Body.lossyScale).inverse * item.Room.Root.worldToLocalMatrix;
				Bounds near = item.Bounds;
				near.Expand(0.15f);
				foreach (Collider collider in item.Room.Root.GetComponentsInChildren<Collider>(true))
				{
					Bounds size;
					if (collider.isTrigger && collider.CompareTag("Ladder") && Tree.Above<InternalProp>(collider.transform) == null && Tree.Above<PieceTag>(collider.transform) == null && SizeOf(collider, out size) && near.Contains(toHome.MultiplyPoint3x4(collider.transform.TransformPoint(size.center)))) item.Grips.Add(collider);
				}
				Equip(item.Room, item.Body.gameObject, item.Source);
			}
			foreach (Collider grip in item.Grips) if (grip != null) grip.enabled = !isAway;
		}

		// The longest side is up, the shortest is how thick it is
		static void Sort(Shape shape)
		{
			Vector3 size = shape.Bounds.size;
			shape.Up = size.x > size.y ? (size.x > size.z ? 0 : 2) : (size.y > size.z ? 1 : 2);
			int one = (shape.Up + 1) % 3, two = (shape.Up + 2) % 3;
			shape.Thin = size[one] < size[two] ? one : two;
			shape.Wide = shape.Thin == one ? two : one;
		}

		// Looks for rungs: thin bars with gaps between them, all the same distance apart
		public static Shape Find(GameObject body)
		{
			List<Vector3> points = new List<Vector3>();
			List<int> triangles = new List<int>();
			foreach (MeshFilter filter in Tree.Under<MeshFilter>(body.transform))
			{
				MeshRenderer renderer = filter.GetComponent<MeshRenderer>();
				if (renderer == null || !renderer.enabled || filter.sharedMesh == null || !filter.sharedMesh.isReadable) continue;
				Matrix4x4 matrix = body.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
				int first = points.Count;
				foreach (Vector3 vertex in filter.sharedMesh.vertices) points.Add(matrix.MultiplyPoint3x4(vertex));
				for (int s = 0; s < filter.sharedMesh.subMeshCount; ++s) if (filter.sharedMesh.GetTopology(s) == MeshTopology.Triangles) foreach (int i in filter.sharedMesh.GetTriangles(s)) triangles.Add(first + i);
			}
			return Find(points, triangles);
		}

		public static Shape Find(IList<Vector3> points, IList<int> triangles)
		{
			return FindRungs(points, triangles) ?? FindHandle(points, triangles);
		}

		// A bar that's held off the wall by its two ends
		static Shape FindHandle(IList<Vector3> points, IList<int> triangles)
		{
			if (triangles.Count < 12) return null;
			Vector3 low = Vector3.one * float.MaxValue, high = -low;
			for (int i = 0; i < triangles.Count; ++i) { Vector3 p = points[triangles[i]]; low = Vector3.Min(low, p); high = Vector3.Max(high, p); }
			Shape shape = new Shape();
			shape.Bounds.SetMinMax(low, high);
			Sort(shape);
			Vector3 size = shape.Bounds.size;
			float tall = size[shape.Up], off = size[shape.Wide];
			if (tall < 0.2f || tall > 1.3f || off < 0.04f || off > tall * 0.75f || size[shape.Thin] > 0.12f) return null;
			float side = 0; // which side the bar is on
			foreach (float share in new[] { 0.35f, 0.5f, 0.65f })
			{
				float from, to;
				if (!Slice(points, triangles, shape.Up, low[shape.Up] + tall * share + 0.0003f, shape.Wide, out from, out to) || to - from > 0.06f || to - from > off * 0.7f) return null;
				float middle = ((from + to) / 2 - low[shape.Wide]) / off - 0.5f;
				if (Mathf.Abs(middle) < 0.12f || side * middle < 0) return null;
				side = middle;
			}
			// both ends have to come back to the wall
			foreach (float end in new[] { 0f, 0.7f })
			{
				float reach = side > 0 ? float.MaxValue : float.MinValue;
				for (int i = 0; i < triangles.Count; ++i)
				{
					Vector3 p = points[triangles[i]];
					float at = (p[shape.Up] - low[shape.Up]) / tall;
					if (at < end || at > end + 0.3f) continue;
					reach = side > 0 ? Mathf.Min(reach, p[shape.Wide]) : Mathf.Max(reach, p[shape.Wide]);
				}
				if (side > 0 ? reach > low[shape.Wide] + off * 0.35f : reach < high[shape.Wide] - off * 0.35f) return null;
			}
			return shape;
		}

		// How far it reaches along one axis where another axis has this value
		static bool Slice(IList<Vector3> points, IList<int> triangles, int across, float value, int along, out float from, out float to)
		{
			from = float.MaxValue;
			to = float.MinValue;
			for (int t = 0; t + 2 < triangles.Count; t += 3)
			{
				for (int k = 0; k < 3; ++k)
				{
					Vector3 a = points[triangles[t + k]], b = points[triangles[t + (k + 1) % 3]];
					float da = a[across] - value, db = b[across] - value;
					if ((da < 0) == (db < 0)) continue;
					float u = Mathf.Lerp(a[along], b[along], da / (da - db));
					from = Mathf.Min(from, u);
					to = Mathf.Max(to, u);
				}
			}
			return from <= to;
		}

		static Shape FindRungs(IList<Vector3> points, IList<int> triangles)
		{
			if (triangles.Count < 12) return null;
			Vector3 low = Vector3.one * float.MaxValue, high = -low;
			for (int i = 0; i < triangles.Count; ++i) { Vector3 p = points[triangles[i]]; low = Vector3.Min(low, p); high = Vector3.Max(high, p); }
			Shape shape = new Shape();
			shape.Bounds.SetMinMax(low, high);
			Sort(shape);
			Vector3 size = shape.Bounds.size;
			if (size[shape.Up] < 0.5f || size[shape.Wide] < 0.12f || size[shape.Wide] > 0.9f || size[shape.Thin] > 0.25f) return null;

			// three lines from the bottom to the top: what's solid, what's open
			const float cell = 0.005f;
			int cells = Mathf.CeilToInt(size[shape.Up] / cell) + 1;
			Shape found = null;
			foreach (float share in new[] { 0.38f, 0.5f, 0.62f })
			{
				bool[] solid = new bool[cells];
				float line = low[shape.Wide] + size[shape.Wide] * share + 0.0007f;
				for (int t = 0; t + 2 < triangles.Count; t += 3)
				{
					float from = float.MaxValue, to = float.MinValue;
					for (int k = 0; k < 3; ++k)
					{
						Vector3 a = points[triangles[t + k]], b = points[triangles[t + (k + 1) % 3]];
						float da = a[shape.Wide] - line, db = b[shape.Wide] - line;
						if ((da < 0) == (db < 0)) continue;
						float u = Mathf.Lerp(a[shape.Up], b[shape.Up], da / (da - db));
						from = Mathf.Min(from, u);
						to = Mathf.Max(to, u);
					}
					if (from > to) continue;
					for (int c = Mathf.Max(0, (int)((from - low[shape.Up]) / cell)); c <= (to - low[shape.Up]) / cell && c < cells; ++c) solid[c] = true;
				}
				int rungs;
				float step;
				if (!AreRungs(solid, cell, out rungs, out step)) return null;
				if (found != null && Mathf.Abs(found.Rungs - rungs) > 1) return null;
				if (found == null || share == 0.5f) { shape.Rungs = rungs; shape.Step = step; found = shape; }
			}
			return found;
		}

		static bool AreRungs(bool[] solid, float cell, out int rungs, out float step)
		{
			List<float> middles = new List<float>();
			step = 0;
			rungs = 0;
			for (int i = 0; i < solid.Length;)
			{
				if (!solid[i]) { ++i; continue; }
				int start = i;
				while (i < solid.Length && solid[i]) ++i;
				float thick = (i - start) * cell;
				if (thick > 0.13f && start > 0 && i < solid.Length) return false; // a board, not a rung
				if (thick <= 0.13f) middles.Add((start + i) * cell / 2);
			}
			rungs = middles.Count;
			if (rungs < 2) return false;
			List<float> steps = new List<float>();
			for (int i = 1; i < rungs; ++i) steps.Add(middles[i] - middles[i - 1]);
			steps.Sort();
			step = steps[steps.Count / 2];
			if (step < 0.13f || step > 0.45f) return false;
			int even = 0;
			foreach (float one in steps) if (Mathf.Abs(one - step) < step * 0.3f) ++even;
			return rungs >= 3 && even >= steps.Count * 0.6f;
		}

		// The space in which kerbals can hold on. It changes when the ladder is turned: it goes on at whichever end is up.
		public class Grip : MonoBehaviour
		{
			public Shape Shape;
			public Room Room;
			BoxCollider box;
			Quaternion last;
			Vector3 lastScale;

			void Start() { Fit(); }

			void Update()
			{
				if (Turned != last || transform.lossyScale != lastScale) Fit();
			}

			// in its cabin: a ring takes it round and round
			Quaternion Turned { get { return Room == null ? transform.rotation : Quaternion.Inverse(Room.Root.rotation) * transform.rotation; } }

			public void Fit()
			{
				if (Shape == null) return;
				if (box == null) box = GetComponent<BoxCollider>();
				last = Turned;
				lastScale = transform.lossyScale;
				Vector3 scale = new Vector3(Mathf.Max(0.01f, Mathf.Abs(lastScale.x)), Mathf.Max(0.01f, Mathf.Abs(lastScale.y)), Mathf.Max(0.01f, Mathf.Abs(lastScale.z)));
				Vector3 low = Shape.Bounds.min, high = Shape.Bounds.max;
				if (Shape.GoesOn && Room != null)
				{
					// a ladder only when it stands upright, a single rung whichever way it's turned
					Vector3 up = Room.Root.TransformDirection(Room.UpAt(Room.Root.InverseTransformPoint(transform.position))).normalized;
					for (int axis = 0; axis < 3; ++axis)
					{
						if (Shape.Rungs > 0 && axis != Shape.Up) continue;
						Vector3 way = Vector3.zero;
						way[axis] = 1;
						float lean = Vector3.Dot(transform.TransformDirection(way).normalized, up);
						if (lean > 0.6f) high[axis] += Above / scale[axis]; else if (lean < -0.6f) low[axis] -= Above / scale[axis];
					}
				}
				// easy to catch: an arm's reach around it, and at least 30 cm wide
				Widen(ref low, ref high, Shape.Thin, high[Shape.Thin] - low[Shape.Thin] + 0.13f / scale[Shape.Thin]);
				Widen(ref low, ref high, Shape.Wide, Mathf.Max(0.3f / scale[Shape.Wide], high[Shape.Wide] - low[Shape.Wide] + (Shape.Rungs > 0 ? 0 : 0.13f / scale[Shape.Wide])));
				box.center = (low + high) / 2;
				box.size = high - low;
			}

			static void Widen(ref Vector3 low, ref Vector3 high, int axis, float least)
			{
				float missing = least - (high[axis] - low[axis]);
				if (missing <= 0) return;
				low[axis] -= missing / 2;
				high[axis] += missing / 2;
			}
		}
	}
}
