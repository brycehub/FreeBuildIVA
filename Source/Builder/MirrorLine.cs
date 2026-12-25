using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Shows on the floor where things get mirrored. Drag it to move it, drag an end to turn it, double-click it to put it
	// back in the middle. Every cabin has its own.
	public class MirrorLine
	{
		enum Grabs { Nothing, Line, Start, End }

		static readonly Color Usual = new Color(1, 0.847f, 0), Over = new Color(1, 0.97f, 0.6f), Edge = new Color(0.07f, 0.07f, 0.07f);

		readonly GameObject body;
		readonly Mesh mesh;
		readonly Material paint, edge;
		readonly List<Vector3> points = new List<Vector3>();
		readonly List<int> inner = new List<int>(), outer = new List<int>();

		Room room;
		Bounds part;
		Vector3 up, along, normal, middle; // "middle" is where it's closest to the middle of the cabin
		float floor, from, to, turn, shift, moved, lookAgainAt;
		bool hasFloor;
		Grabs over, held;
		float grabbedAt, clickedAt;
		Vector3 pivot;
		Quaternion level = Quaternion.identity, here0 = Quaternion.identity; // in a ring, the line is at the player's feet
		float height; // of their eyes, from the axle

		public bool IsHeld { get { return held != Grabs.Nothing; } }
		public bool IsOver { get { return over != Grabs.Nothing; } }

		public MirrorLine()
		{
			body = new GameObject("InteriorBuilder mirror line") { layer = 20 };
			mesh = new Mesh();
			mesh.MarkDynamic();
			body.AddComponent<MeshFilter>().sharedMesh = mesh;
			MeshRenderer renderer = body.AddComponent<MeshRenderer>();
			Shader shader = Shader.Find("KSP/UnlitColor") ?? Shader.Find("Unlit/Color");
			paint = new Material(shader) { color = Usual };
			edge = new Material(shader) { color = Edge };
			renderer.sharedMaterials = new[] { edge, paint };
			renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			renderer.receiveShadows = false;
			body.SetActive(false);
		}

		// Everything on one side goes to the other side of this plane, in the cabin's own space
		public static void Plane(Room room, out Vector3 normal, out float shift)
		{
			normal = Quaternion.AngleAxis(room.MirrorTurn, room.Up) * Room.NearestAxis(Vector3.Cross(room.Up, room.Front));
			shift = room.MirrorShift + Middle(room, normal);
		}

		// A ring is mirrored from one side wall to the other
		static float Middle(Room room, Vector3 normal) { return room.IsRing ? room.RingMiddle * normal.z : 0; }

		public void Hide()
		{
			held = over = Grabs.Nothing;
			if (body.activeSelf) body.SetActive(false);
		}

		// Returns true while the mouse is on it. "inTheWay" is the first solid thing under the mouse, if there is any.
		public bool Update(Room here, Vector3 eye, Ray mouse, RaycastHit? inTheWay, bool canGrab, bool snap, out string word)
		{
			word = null;
			if (here == null || here.Model == null || !here.IsReady) { Hide(); return false; }
			Bounds now = here.PartOf(eye);
			Quaternion turned = here.TurnTo(eye);
			bool hasWalked = here.IsRing && Quaternion.Angle(turned, here0) > 4;
			if (held == Grabs.Nothing && (here != room || (now != part && !here.IsRing) || hasWalked || here.MirrorTurn != turn || here.MirrorShift != moved || Time.unscaledTime > lookAgainAt))
			{
				room = here;
				part = now;
				level = here0 = turned;
				height = new Vector2(eye.x, eye.y).magnitude;
				Find();
				Draw();
			}
			if (!hasFloor) { Hide(); return false; }
			if (!body.activeSelf) body.SetActive(true);
			body.transform.position = room.Root.position;
			body.transform.rotation = room.Root.rotation * level;

			// where the mouse points at on the floor
			Vector3 start = Leveled(mouse.origin), way = Quaternion.Inverse(room.Root.rotation * level) * mouse.direction;
			float down = Vector3.Dot(way, up), far = Mathf.Abs(down) < 0.01f ? -1 : (floor - Vector3.Dot(start, up)) / down;
			Vector3 at = start + way * far;
			if (held != Grabs.Nothing)
			{
				if (!Input.GetMouseButton(0)) held = Grabs.Nothing;
				else if (far > 0 && far < 15) Drag(at, snap);
				Find();
				Draw();
				return true;
			}
			Grabs before = over;
			over = canGrab && far > 0 && far < 12 && IsFree(inTheWay, far) ? Under(at, far) : Grabs.Nothing;
			if (over != before) Draw();
			if (over == Grabs.Nothing) return false;
			word = "Mirror line";
			if (!Input.GetMouseButtonDown(0)) return true;
			if (Time.unscaledTime - clickedAt < 0.35f)
			{
				room.MirrorTurn = room.MirrorShift = 0;
				clickedAt = 0;
				return true;
			}
			clickedAt = Time.unscaledTime;
			held = over;
			grabbedAt = Vector3.Dot(at, normal) - shift;
			pivot = middle + along * ((from + to) / 2);
			return true;
		}

		Vector3 Leveled(Vector3 world) { return Quaternion.Inverse(level) * room.Root.InverseTransformPoint(world); }

		// Door sills and rugs are a bit higher than the floor, those don't count as in the way
		bool IsFree(RaycastHit? hit, float far)
		{
			return hit == null || hit.Value.distance > far - 0.05f || Vector3.Dot(Leveled(hit.Value.point), up) < floor + 0.07f;
		}

		Grabs Under(Vector3 at, float far)
		{
			float a = Vector3.Dot(at - middle, along), b = Mathf.Abs(Vector3.Dot(at, normal) - shift), near = 0.025f + 0.012f * far;
			if (!room.IsRing) // there the line goes all the way round, so it can't be turned
			{
				if (Mathf.Abs(a - from) < 0.05f + near && b < 0.05f + near) return Grabs.Start;
				if (Mathf.Abs(a - to) < 0.05f + near && b < 0.05f + near) return Grabs.End;
			}
			if (a > from && a < to && (b < near || (b < 0.13f && Mathf.Abs(a - (from + to) / 2) < 0.06f))) return Grabs.Line;
			return Grabs.Nothing;
		}

		void Drag(Vector3 at, bool snap)
		{
			if (held == Grabs.Line)
			{
				float zero = Middle(room, normal), wanted = Vector3.Dot(at, normal) - grabbedAt - zero;
				if (snap) wanted = Mathf.Round(wanted / Settings.SnapStep) * Settings.SnapStep;
				if (Mathf.Abs(wanted) < 0.025f) wanted = 0; // it likes the middle
				float center = Vector3.Dot(part.center, normal) - zero, reach = Reach(normal);
				room.MirrorShift = Mathf.Clamp(wanted, center - reach, center + reach);
				return;
			}
			Vector3 arm = at - pivot;
			arm -= up * Vector3.Dot(arm, up);
			if (arm.magnitude < 0.1f) return;
			if (held == Grabs.Start) arm = -arm;
			Vector3 side = Room.NearestAxis(Vector3.Cross(up, room.Front)), usual = Vector3.Cross(up, side);
			float angle = Vector3.SignedAngle(usual, arm, up), step = snap ? 15 : 1;
			angle = Mathf.Round(angle / step) * step;
			// a line looks the same after half a turn, but the end in hand has to stay in hand
			if (angle > 90) { angle -= 180; held = held == Grabs.Start ? Grabs.End : Grabs.Start; }
			else if (angle <= -90) { angle += 180; held = held == Grabs.Start ? Grabs.End : Grabs.Start; }
			room.MirrorTurn = angle;
			Vector3 turned;
			float old;
			Plane(room, out turned, out old);
			room.MirrorShift = Vector3.Dot(pivot, turned);
			if (Mathf.Abs(room.MirrorShift) < 0.002f) room.MirrorShift = 0;
		}

		float Reach(Vector3 way) { return Mathf.Abs(part.extents.x * way.x) + Mathf.Abs(part.extents.y * way.y) + Mathf.Abs(part.extents.z * way.z); }

		// Looks for the floor below the line, and how far that goes
		void Find()
		{
			lookAgainAt = Time.unscaledTime + 1;
			up = room.Up;
			turn = room.MirrorTurn;
			moved = room.MirrorShift;
			Physics.SyncTransforms();
			if (room.IsRing) FindSpot();
			Plane(room, out normal, out shift);
			along = Vector3.Cross(up, normal);
			middle = part.center + normal * (shift - Vector3.Dot(part.center, normal));
			const float Step = 0.08f;
			float half = room.IsRing ? 1.2f : Reach(along);
			List<Vector2> hits = new List<Vector2>(); // how far along, and how high
			Dictionary<int, int> levels = new Dictionary<int, int>();
			for (float a = -half; a <= half; a += Step)
			{
				Vector3 place = middle + along * a;
				if (!room.IsRing && !part.Contains(place)) continue;
				RaycastHit hit;
				if (!Physics.Raycast(room.Root.TransformPoint(level * place), room.Root.rotation * (level * -up), out hit, 4, 1 << Session.PickLayer)) continue;
				float high = Vector3.Dot(Leveled(hit.point), up);
				hits.Add(new Vector2(a, high));
				int row = Mathf.RoundToInt(high / 0.04f), count;
				levels.TryGetValue(row, out count);
				levels[row] = count + 1;
			}
			// the lowest level that's more than a dent is the floor, the rest is furniture
			int lowest = int.MaxValue;
			foreach (KeyValuePair<int, int> row in levels) if (row.Value >= Mathf.Max(2, hits.Count / 8) && row.Key < lowest) lowest = row.Key;
			hasFloor = lowest != int.MaxValue;
			if (!hasFloor) return;
			from = float.MaxValue;
			to = float.MinValue;
			floor = float.MinValue;
			foreach (Vector2 hit in hits)
			{
				if (Mathf.Abs(hit.y / 0.04f - lowest) > 1) continue;
				from = Mathf.Min(from, hit.x);
				to = Mathf.Max(to, hit.x);
				floor = Mathf.Max(floor, hit.y);
			}
			// not right up against the walls, the ends have to be easy to get at
			from += 0.06f;
			to -= 0.06f;
			if (to - from < 0.3f) hasFloor = false;
		}

		// The bit of the ring the player is in, turned to lie flat
		void FindSpot()
		{
			RaycastHit hit;
			Bounds all = room.Bounds;
			if (Physics.Raycast(room.Root.TransformPoint(level * new Vector3(0, -height, room.RingMiddle)), room.Root.rotation * (level * -up), out hit, 4, 1 << Session.PickLayer))
			{
				Vector3 down = -(Quaternion.Inverse(room.Root.rotation) * hit.normal);
				down.z = 0;
				if (down.magnitude > 0.5f && Quaternion.Angle(room.TurnTo(down), level) < 15)
				{
					Quaternion before = level;
					level = room.TurnTo(down);
					foot = (Quaternion.Inverse(level) * (before * new Vector3(0, -height, 0))).x;
				}
				else foot = 0;
			}
			part = new Bounds(new Vector3(foot, -height, all.center.z), new Vector3(2.4f, 2, all.size.z));
		}

		float foot; // how far the player is from the middle of a flat floor

		void Draw()
		{
			points.Clear();
			inner.Clear();
			outer.Clear();
			mesh.Clear();
			if (!hasFloor) return;
			bool isLit = over != Grabs.Nothing || held != Grabs.Nothing;
			paint.color = isLit ? Over : Usual;
			float wide = isLit ? 0.011f : 0.008f;
			for (int layer = 0; layer < 2; ++layer)
			{
				float more = layer == 0 ? 0.005f : 0, high = layer == 0 ? 0.005f : 0.007f, center = (from + to) / 2;
				List<int> into = layer == 0 ? outer : inner;
				Flat(into, high, At(from, -wide - more), At(to, -wide - more), At(to, wide + more), At(from, wide + more));
				foreach (float a in new[] { from, to }) Disc(into, high + 0.0005f, a, 0.038f + more);
				for (int side = -1; side <= 1; side += 2) Flat(into, high + 0.0005f, At(center - 0.04f - more, side * (0.035f - more)), At(center + 0.04f + more, side * (0.035f - more)), At(center, side * (0.095f + more * 1.6f)));
			}
			mesh.SetVertices(points);
			mesh.subMeshCount = 2;
			mesh.SetTriangles(outer, 0);
			mesh.SetTriangles(inner, 1);
			mesh.RecalculateBounds();
		}

		Vector2 At(float a, float b) { return new Vector2(a, b); }

		void Disc(List<int> into, float high, float a, float radius)
		{
			Vector2[] shape = new Vector2[20];
			for (int i = 0; i < shape.Length; ++i) shape[i] = At(a + Mathf.Cos(i * Mathf.PI / 10) * radius, Mathf.Sin(i * Mathf.PI / 10) * radius);
			Flat(into, high, shape);
		}

		// A flat shape on the floor, to be seen from both sides
		void Flat(List<int> into, float high, params Vector2[] shape)
		{
			int first = points.Count;
			Vector3 level = middle + up * (floor + high - Vector3.Dot(middle, up));
			foreach (Vector2 p in shape) points.Add(level + along * p.x + normal * p.y);
			for (int i = 2; i < shape.Length; ++i) into.AddRange(new[] { first, first + i - 1, first + i, first, first + i, first + i - 1 });
		}

		public void Destroy()
		{
			Object.Destroy(body);
			Object.Destroy(mesh);
			Object.Destroy(paint);
			Object.Destroy(edge);
		}
	}
}
