using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// In many cabins what you bump into is one closed shape without looks, drawn around the walls and the furniture together. When
	// the player takes a rack away, that shape still had a rack in it. This opens it up where the furniture was: the space of each
	// thing that's gone is added to the space you can walk around in. It stays closed, so nobody falls out of the ship.
	public class Bumpers
	{
		const int Layer = 16;
		const float Wait = 0.25f; // seconds after the last change
		const float Spare = 0.06f; // what's between two things that stood next to each other goes as well
		const float Reach = 0.33f; // the shape can be this far in front of the furniture
		const float Tile = 0.35f, Finest = 0.04f;

		class Shape
		{
			public MeshCollider Collider;
			public Mesh Whole, Now;
		}

		// A space with flat sides: inside is behind all of them
		class Space
		{
			public List<Plane> Sides = new List<Plane>();
			public Bounds Around;
			public Vector3[] Corners;
			public bool IsStraight; // its sides go along the cabin's own
		}

		class Triangle { public Vector3 A, B, C; }

		class Work
		{
			public Shape Shape;
			public Vector3[] Points;
			public int[] Triangles;
			public Matrix4x4 ToRoom;
			public List<Vector3> Result; // three for each triangle, in the cabin's space. Nothing if it can stay as it is
			public bool IsBarrier; // a shape you're in, not a thing that stands in the room
		}

		readonly Room room;
		readonly List<Shape> shapes = new List<Shape>();
		readonly List<Collider> off = new List<Collider>();
		bool isOld, isBusy;
		float at;
		volatile List<Work> ready;

		public Bumpers(Room room) { this.room = room; }

		public void Changed()
		{
			isOld = true;
			at = Time.unscaledTime + Wait;
		}

		public bool IsDone { get { return !isOld && !isBusy; } }

		// Every frame
		public void Update()
		{
			if (ready != null)
			{
				List<Work> done = ready;
				ready = null;
				isBusy = false;
				if (!isOld) foreach (Work work in done) Finish(work); // or it's about to be done again
			}
			if (!isOld || isBusy || Time.unscaledTime < at) return;
			isOld = false;
			try { Start(); }
			catch (Exception error) { Debug.LogError("[FreeBuildIVA] couldn't clear the space of what was taken out of " + room.Model.internalName + ": " + error); }
		}

		void Start()
		{
			List<KeyValuePair<Space, Vector3>> free = new List<KeyValuePair<Space, Vector3>>();
			foreach (Item item in room.Items)
			{
				if (!item.IsStock || item.Body == null || !item.Gone && !IsAway(item)) continue;
				Space space = SpaceOf(item);
				if (space != null) free.Add(new KeyValuePair<Space, Vector3>(space, room.UpAt(space.Around.center)));
			}
			foreach (Collider collider in off) if (collider != null) collider.enabled = true;
			off.Clear();
			List<Work> all = new List<Work>();
			foreach (Collider collider in room.Root.GetComponentsInChildren<Collider>(true))
			{
				if (collider.isTrigger || collider.gameObject.layer != Layer || !IsCabins(collider.transform)) continue;
				MeshCollider solid = collider as MeshCollider;
				if (solid == null || solid.convex) { if (collider.enabled && free.Count > 0 && IsSmall(BoxOf(collider), room.Bounds) && IsIn(free, BoxOf(collider))) { collider.enabled = false; off.Add(collider); } continue; }
				Shape shape = shapes.Find(s => s.Collider == solid);
				if (shape == null) { if (free.Count == 0) continue; shapes.Add(shape = new Shape { Collider = solid }); }
				if (shape.Now == null || solid.sharedMesh != shape.Now) shape.Whole = solid.sharedMesh; // it's new, or someone else changed it
				if (shape.Whole == null || !shape.Whole.isReadable) continue;
				all.Add(new Work { Shape = shape, Points = shape.Whole.vertices, Triangles = Pieces.AllTriangles(shape.Whole), ToRoom = room.Root.worldToLocalMatrix * solid.transform.localToWorldMatrix });
			}
			shapes.RemoveAll(s => s.Collider == null);
			if (all.Count == 0) return;
			if (free.Count == 0) { foreach (Work work in all) Finish(work); return; }
			Bounds most = room.Bounds;
			if (room.Walkway.HasValue) most.Encapsulate(room.Walkway.Value);
			most.Expand(0.04f);
			bool isRing = room.IsRing;
			Bounds own = room.Bounds;
			isBusy = true;
			string name = room.Model.internalName;
			ThreadPool.QueueUserWorkItem(_ =>
			{
				foreach (Work work in all)
				{
					try { Open(work, free, most, own, isRing); }
					catch (Exception error) { work.Result = null; Debug.LogError("[FreeBuildIVA] couldn't clear the space of what was taken out of " + name + ": " + error); }
				}
				ready = all;
			});
		}

		static bool IsAway(Item item)
		{
			Pose now = item.Now;
			return Vector3.Distance(now.Position, item.Home.Position) > 0.05f || Quaternion.Angle(now.Rotation, item.Home.Rotation) > 10 || now.Scale < item.Home.Scale * 0.9f;
		}

		// The cabin's own, not that of a door, something loose, or something the player put there
		bool IsCabins(Transform from)
		{
			if (Room.PropAbove(from, room.Root) != null) return false;
			for (Transform t = from; t != null && t != room.Root; t = t.parent)
				if (t.name.StartsWith("InteriorBuilder", StringComparison.Ordinal) || t.name == Domes.GroundName || t.GetComponent<PlacedTag>() != null || t.GetComponent<PieceTag>() != null || t.GetComponent<Kerbal>() != null || t.GetComponent<Rigidbody>() != null || t.name.StartsWith("FreeBuildIVA", StringComparison.Ordinal) && t.name != "FreeBuildIVA collider") return false;
			foreach (Item item in room.Items) if (item.Body != null && from.IsChildOf(item.Body)) return false;
			return true;
		}

		Bounds BoxOf(Collider collider)
		{
			Matrix4x4 toRoom = room.Root.worldToLocalMatrix * collider.transform.localToWorldMatrix;
			BoxCollider box = collider as BoxCollider;
			MeshCollider mesh = collider as MeshCollider;
			if (box != null) return WallPatch.Transformed(new Bounds(box.center, box.size), toRoom);
			if (mesh != null && mesh.sharedMesh != null) return WallPatch.Transformed(mesh.sharedMesh.bounds, toRoom);
			return new Bounds(Vector3.one * 1e6f, Vector3.zero);
		}

		// Furniture, and not the walls around everything
		static bool IsSmall(Bounds box, Bounds cabin) { return Volume(box) < Volume(cabin) * 0.2f; }

		static bool IsIn(List<KeyValuePair<Space, Vector3>> free, Bounds box)
		{
			foreach (KeyValuePair<Space, Vector3> pair in free) if (Share(box, pair.Key.Around) > 0.6f) return true;
			return false;
		}

		// How much of the first one is in the second
		static float Share(Bounds a, Bounds of)
		{
			a.Expand(0.02f);
			of.Expand(Spare * 2);
			Vector3 both = Vector3.Min(a.max, of.max) - Vector3.Max(a.min, of.min);
			if (both.x <= 0 || both.y <= 0 || both.z <= 0) return 0;
			return both.x * both.y * both.z / (a.size.x * a.size.y * a.size.z);
		}

		// Where it was when the cabin was new
		Space SpaceOf(Item item)
		{
			Vector3 size = item.Body.lossyScale, top = room.Root.lossyScale;
			float scale = Mathf.Max(1e-4f, item.Scale) / Mathf.Max(1e-4f, item.Home.Scale);
			size = new Vector3(Mathf.Abs(size.x / top.x), Mathf.Abs(size.y / top.y), Mathf.Abs(size.z / top.z)) / scale;
			Vector3 half = Vector3.Scale(item.Bounds.extents, size), middle = item.Home.Position + item.Home.Rotation * Vector3.Scale(item.Bounds.center, size);
			if (half.magnitude < 0.03f) return null;
			return Box(middle, half, item.Home.Rotation);
		}

		static Space Box(Vector3 middle, Vector3 half, Quaternion turn)
		{
			Space space = new Space { IsStraight = true };
			Vector3[] axes = { turn * Vector3.right, turn * Vector3.up, turn * Vector3.forward };
			foreach (Vector3 axis in axes) space.IsStraight &= Mathf.Max(Mathf.Abs(axis.x), Mathf.Max(Mathf.Abs(axis.y), Mathf.Abs(axis.z))) > 0.9986f; // 3 degrees
			if (space.IsStraight)
			{
				Vector3 all = Vector3.zero;
				for (int i = 0; i < 3; ++i) for (int k = 0; k < 3; ++k) all[k] += Mathf.Abs(axes[i][k]) * half[i];
				half = all;
				axes = new[] { Vector3.right, Vector3.up, Vector3.forward };
			}
			for (int i = 0; i < 3; ++i)
			{
				float along = Vector3.Dot(axes[i], middle);
				space.Sides.Add(new Plane(axes[i], -(along + half[i])));
				space.Sides.Add(new Plane(-axes[i], along - half[i]));
			}
			Settle(space);
			return space;
		}

		static void Settle(Space space)
		{
			List<Vector3> corners = new List<Vector3>();
			for (int i = 0; i < space.Sides.Count; ++i) corners.AddRange(Face(space, i));
			space.Corners = corners.ToArray();
			if (corners.Count == 0) return;
			space.Around = new Bounds(corners[0], Vector3.zero);
			foreach (Vector3 corner in corners) space.Around.Encapsulate(corner);
		}

		// One of its sides, as a flat shape
		static List<Vector3> Face(Space space, int side)
		{
			Plane plane = space.Sides[side];
			Vector3 middle = plane.normal * -plane.distance, right = Vector3.Cross(plane.normal, Mathf.Abs(plane.normal.y) > 0.8f ? Vector3.right : Vector3.up).normalized * 50, up = Vector3.Cross(right, plane.normal).normalized * 50;
			List<Vector3> shape = new List<Vector3> { middle - right - up, middle + right - up, middle + right + up, middle - right + up };
			for (int i = 0; i < space.Sides.Count && shape.Count > 2; ++i) if (i != side) shape = Cut(shape, space.Sides[i], false);
			return shape.Count < 3 ? new List<Vector3>() : shape;
		}

		static List<Vector3> Cut(List<Vector3> shape, Plane plane, bool isBeyond)
		{
			List<Vector3> kept = new List<Vector3>(shape.Count + 1);
			float side = isBeyond ? 1 : -1;
			for (int i = 0; i < shape.Count; ++i)
			{
				Vector3 a = shape[i], b = shape[(i + 1) % shape.Count];
				float da = plane.GetDistanceToPoint(a) * side, db = plane.GetDistanceToPoint(b) * side;
				if (Mathf.Abs(da) < 1e-5f) da = 0;
				if (Mathf.Abs(db) < 1e-5f) db = 0;
				if (da >= 0) kept.Add(a);
				if (da > 0 && db < 0 || da < 0 && db > 0) kept.Add(Vector3.Lerp(a, b, da / (da - db)));
			}
			return kept;
		}

		static float Area(List<Vector3> shape)
		{
			Vector3 sum = Vector3.zero;
			for (int i = 2; i < shape.Count; ++i) sum += Vector3.Cross(shape[i - 1] - shape[0], shape[i] - shape[0]);
			return sum.magnitude / 2;
		}

		// ---- from here on it's numbers only, in the background ----

		// What's left of some flat shapes outside of a space
		static List<List<Vector3>> Outside(List<List<Vector3>> shapes, Space space)
		{
			List<List<Vector3>> kept = new List<List<Vector3>>(shapes.Count);
			foreach (List<Vector3> shape in shapes)
			{
				bool isClear = false;
				foreach (Plane side in space.Sides)
				{
					bool isBeyond = true;
					foreach (Vector3 point in shape) if (side.GetDistanceToPoint(point) < -1e-4f) { isBeyond = false; break; }
					if (isBeyond) { isClear = true; break; }
				}
				if (isClear) { kept.Add(shape); continue; }
				List<Vector3> rest = shape;
				foreach (Plane side in space.Sides)
				{
					List<Vector3> beyond = Cut(rest, side, true);
					if (beyond.Count > 2 && Area(beyond) > 1e-7f) kept.Add(beyond);
					rest = Cut(rest, side, false);
					if (rest.Count < 3) break;
				}
			}
			return kept;
		}

		// Tells in from out. How often the walls go around a spot is worked out properly for a few of them, and for everything
		// close to those it only matters which walls are in between.
		class Field
		{
			const float Cell = 0.25f;
			static readonly Vector3 shift = new Vector3(0.0137f, 0.0071f, 0.0193f); // or it runs along a wall
			readonly List<Triangle> walls;
			readonly Dictionary<Vector3Int, List<Triangle>> near = new Dictionary<Vector3Int, List<Triangle>>();
			readonly Dictionary<Vector3Int, int> known = new Dictionary<Vector3Int, int>();
			readonly HashSet<Triangle> tried = new HashSet<Triangle>();
			readonly Bounds size;

			public Field(List<Triangle> walls)
			{
				this.walls = walls;
				size = new Bounds(walls[0].A, Vector3.zero);
				foreach (Triangle wall in walls)
				{
					Vector3 low = Vector3.Min(wall.A, Vector3.Min(wall.B, wall.C)), high = Vector3.Max(wall.A, Vector3.Max(wall.B, wall.C));
					size.Encapsulate(low);
					size.Encapsulate(high);
					Vector3Int first = Vector3Int.FloorToInt((low - Vector3.one * 0.001f) / Cell), last = Vector3Int.FloorToInt((high + Vector3.one * 0.001f) / Cell);
					for (int x = first.x; x <= last.x; ++x)
						for (int y = first.y; y <= last.y; ++y)
							for (int z = first.z; z <= last.z; ++z)
							{
								List<Triangle> list;
								if (!near.TryGetValue(new Vector3Int(x, y, z), out list)) near.Add(new Vector3Int(x, y, z), list = new List<Triangle>());
								list.Add(wall);
							}
				}
			}

			public bool IsInside(Vector3 at)
			{
				if (!size.Contains(at)) return false;
				Vector3Int key = Vector3Int.RoundToInt((at - shift) / Cell);
				Vector3 from = (Vector3)key * Cell + shift;
				int around;
				if (!known.TryGetValue(key, out around)) known.Add(key, around = Around(from));
				Vector3Int first = Vector3Int.FloorToInt(Vector3.Min(from, at) / Cell), last = Vector3Int.FloorToInt(Vector3.Max(from, at) / Cell);
				tried.Clear();
				for (int x = first.x; x <= last.x; ++x)
					for (int y = first.y; y <= last.y; ++y)
						for (int z = first.z; z <= last.z; ++z)
						{
							List<Triangle> list;
							if (near.TryGetValue(new Vector3Int(x, y, z), out list)) foreach (Triangle wall in list) if (tried.Add(wall)) around += Crossing(wall, from, at);
						}
				return around != 0;
			}

			// The solid angle of it all
			int Around(Vector3 from)
			{
				double sum = 0;
				foreach (Triangle wall in walls)
				{
					Vector3 a = wall.A - from, b = wall.B - from, c = wall.C - from;
					float la = a.magnitude, lb = b.magnitude, lc = c.magnitude;
					sum += Math.Atan2(Vector3.Dot(a, Vector3.Cross(b, c)), la * lb * lc + Vector3.Dot(a, b) * lc + Vector3.Dot(b, c) * la + Vector3.Dot(c, a) * lb);
				}
				return (int)Math.Round(sum / (2 * Math.PI));
			}

			public static int Crossing(Triangle wall, Vector3 from, Vector3 to)
			{
				if (from.x < wall.A.x && from.x < wall.B.x && from.x < wall.C.x && to.x < wall.A.x && to.x < wall.B.x && to.x < wall.C.x || from.x > wall.A.x && from.x > wall.B.x && from.x > wall.C.x && to.x > wall.A.x && to.x > wall.B.x && to.x > wall.C.x
					|| from.y < wall.A.y && from.y < wall.B.y && from.y < wall.C.y && to.y < wall.A.y && to.y < wall.B.y && to.y < wall.C.y || from.y > wall.A.y && from.y > wall.B.y && from.y > wall.C.y && to.y > wall.A.y && to.y > wall.B.y && to.y > wall.C.y
					|| from.z < wall.A.z && from.z < wall.B.z && from.z < wall.C.z && to.z < wall.A.z && to.z < wall.B.z && to.z < wall.C.z || from.z > wall.A.z && from.z > wall.B.z && from.z > wall.C.z && to.z > wall.A.z && to.z > wall.B.z && to.z > wall.C.z) return 0;
				Vector3 way = to - from, a = wall.B - wall.A, b = wall.C - wall.A, p = Vector3.Cross(way, b);
				float turn = Vector3.Dot(a, p);
				if (Mathf.Abs(turn) < 1e-12f) return 0;
				Vector3 t = from - wall.A;
				float u = Vector3.Dot(t, p) / turn;
				if (u < 0 || u > 1) return 0;
				Vector3 q = Vector3.Cross(t, a);
				float v = Vector3.Dot(way, q) / turn, far = Vector3.Dot(b, q) / turn;
				if (v < 0 || u + v > 1 || far < 0 || far > 1) return 0;
				return turn > 0 ? 1 : -1;
			}
		}

		static void Open(Work work, List<KeyValuePair<Space, Vector3>> free, Bounds most, Bounds own, bool isRing)
		{
			Vector3[] points = new Vector3[work.Points.Length];
			for (int i = 0; i < points.Length; ++i) points[i] = work.ToRoom.MultiplyPoint3x4(work.Points[i]);
			List<List<int>> loose = Domes.Loose(points, work.Triangles);
			List<Triangle> walls = new List<Triangle>();
			bool isLess = false, isMirrored = work.ToRoom.determinant < 0;
			foreach (List<int> piece in loose)
			{
				Bounds box = new Bounds(points[piece[0]], Vector3.zero);
				foreach (int corner in piece) box.Encapsulate(points[corner]);
				if (loose.Count > 1 && IsSmall(box, own) && IsIn(free, box)) { isLess = true; continue; } // the bit that belongs to something that's gone
				for (int i = 0; i + 2 < piece.Count; i += 3) walls.Add(new Triangle { A = points[piece[i]], B = points[piece[i + (isMirrored ? 2 : 1)]], C = points[piece[i + (isMirrored ? 1 : 2)]] });
			}
			if (walls.Count == 0) { if (isLess) work.Result = new List<Vector3>(); return; }
			int solid = walls.Count;
			List<Lid> lids = Lids(walls);
			foreach (Lid lid in lids) walls.AddRange(lid.Cover); // only to tell in from out
			Field field = new Field(walls);
			foreach (Lid lid in lids) if (field.IsInside(lid.Middle + lid.Way * 0.03f) && !field.IsInside(lid.Middle - lid.Way * 0.03f)) lid.Way = -lid.Way;
			Bounds size = new Bounds(walls[0].A, Vector3.zero);
			foreach (Triangle wall in walls) { size.Encapsulate(wall.A); size.Encapsulate(wall.B); size.Encapsulate(wall.C); }
			int inside = 0;
			for (int i = 0; i < 125; ++i) if (field.IsInside(size.min + Vector3.Scale(size.size, new Vector3((i % 5 + 0.53f) / 5, (i / 5 % 5 + 0.51f) / 5, (i / 25 + 0.52f) / 5)))) ++inside;
			work.IsBarrier = inside > 12;
			List<Space> spaces = new List<Space>();
			if (work.IsBarrier)
			{
				foreach (KeyValuePair<Space, Vector3> pair in free)
				{
					float floor = isRing ? float.MinValue : FloorOf(walls, pair.Value, size);
					Space grown = Grow(pair.Key, pair.Value, floor, field, most, lids);
					if (grown != null && Matters(grown, field)) spaces.Add(grown);
				}
				Join(spaces, lids);
			}
			List<Triangle> usual = walls.GetRange(0, solid);
			for (int again = 0; again < 9; ++again)
			{
				if (spaces.Count == 0 && !isLess) return;
				int old;
				List<Vector3> result = Compose(usual, spaces, field, out old);
				HashSet<Space> wrong = spaces.Count == 0 ? new HashSet<Space>() : Leaks(result, old, usual, lids, spaces, size);
				if (wrong.Count == 0) { work.Result = result; return; }
				spaces.RemoveAll(wrong.Contains);
			}
		}

		static List<Vector3> Compose(List<Triangle> walls, List<Space> spaces, Field field, out int old)
		{
			List<Vector3> result = new List<Vector3>();
			foreach (Triangle wall in walls)
			{
				List<List<Vector3>> left = new List<List<Vector3>> { new List<Vector3> { wall.A, wall.B, wall.C } };
				foreach (Space space in spaces) left = Outside(left, space);
				foreach (List<Vector3> shape in left) Add(result, shape);
			}
			old = result.Count;
			for (int i = 0; i < spaces.Count; ++i)
				for (int side = 0; side < spaces[i].Sides.Count; ++side)
				{
					List<Vector3> face = Face(spaces[i], side);
					if (face.Count < 3) continue;
					List<List<Vector3>> left = new List<List<Vector3>> { face };
					for (int k = 0; k < spaces.Count && left.Count > 0; ++k) if (k != i && spaces[k].Around.Intersects(spaces[i].Around)) left = Outside(left, spaces[k]);
					foreach (List<Vector3> shape in left) Close(result, shape, -spaces[i].Sides[side].normal, field);
				}
			return result;
		}

		// A tube is open at its ends, and at doors. This closes them.
		class Lid
		{
			public readonly List<Triangle> Cover = new List<Triangle>();
			public Vector3 Middle, Way; // and out of the cabin
			public float Around;
			public bool IsDoor; // flat, and not too small or too big for one
		}

		static List<Lid> Lids(List<Triangle> walls)
		{
			Dictionary<Vector3Int, int> spots = new Dictionary<Vector3Int, int>();
			List<Vector3> points = new List<Vector3>();
			Func<Vector3, int> spotOf = p =>
			{
				Vector3Int key = Vector3Int.RoundToInt(p * 1000);
				int spot;
				if (!spots.TryGetValue(key, out spot)) { spots.Add(key, spot = points.Count); points.Add(p); }
				return spot;
			};
			Dictionary<long, int> edges = new Dictionary<long, int>();
			foreach (Triangle wall in walls)
			{
				int[] own = { spotOf(wall.A), spotOf(wall.B), spotOf(wall.C) };
				for (int i = 0; i < 3; ++i)
				{
					long a = own[i], b = own[(i + 1) % 3];
					if (a == b) continue;
					int count;
					if (edges.TryGetValue(b << 32 | a, out count) && count > 0) { edges[b << 32 | a] = count - 1; continue; }
					edges.TryGetValue(a << 32 | b, out count);
					edges[a << 32 | b] = count + 1;
				}
			}
			int[] parent = new int[points.Count];
			for (int i = 0; i < parent.Length; ++i) parent[i] = i;
			Func<int, int> top = i => { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; };
			foreach (KeyValuePair<long, int> edge in edges) if (edge.Value > 0) parent[top((int)(edge.Key & 0xffffffff))] = top((int)(edge.Key >> 32));
			Dictionary<int, Vector4> middles = new Dictionary<int, Vector4>();
			foreach (KeyValuePair<long, int> edge in edges)
			{
				if (edge.Value <= 0) continue;
				Vector3 from = points[(int)(edge.Key >> 32)], to = points[(int)(edge.Key & 0xffffffff)];
				float length = Vector3.Distance(from, to);
				Vector4 sum;
				middles.TryGetValue(top((int)(edge.Key >> 32)), out sum);
				Vector3 half = (from + to) / 2 * length;
				middles[top((int)(edge.Key >> 32))] = sum + new Vector4(half.x, half.y, half.z, length);
			}
			Dictionary<int, Lid> lids = new Dictionary<int, Lid>();
			foreach (KeyValuePair<long, int> edge in edges)
			{
				if (edge.Value <= 0) continue;
				int number = top((int)(edge.Key >> 32));
				Vector4 sum = middles[number];
				Lid lid;
				if (!lids.TryGetValue(number, out lid)) lids.Add(number, lid = new Lid { Middle = new Vector3(sum.x, sum.y, sum.z) / Mathf.Max(1e-5f, sum.w), Around = sum.w });
				Triangle cover = new Triangle { A = points[(int)(edge.Key & 0xffffffff)], B = points[(int)(edge.Key >> 32)], C = lid.Middle };
				lid.Cover.Add(cover);
				lid.Way += Vector3.Cross(cover.B - cover.A, cover.C - cover.A);
			}
			foreach (Lid lid in lids.Values)
			{
				float area = 0;
				foreach (Triangle cover in lid.Cover) area += Vector3.Cross(cover.B - cover.A, cover.C - cover.A).magnitude;
				lid.IsDoor = lid.Around > 0.9f && lid.Around < 9 && lid.Way.magnitude > area * 0.95f;
				lid.Way = lid.Way.normalized;
			}
			return new List<Lid>(lids.Values);
		}

		// A doorway stays as open as it was: nothing that was taken out next to it reaches through it
		static bool IsAcross(Lid lid, Space space, float edge)
		{
			if (!lid.IsDoor) return false;
			float covered = 0;
			foreach (Triangle cover in lid.Cover)
			{
				List<Vector3> shape = new List<Vector3> { cover.A, cover.B, cover.C };
				foreach (Plane side in space.Sides)
				{
					shape = Cut(shape, new Plane(side.normal, side.distance - edge), false);
					if (shape.Count < 3) break;
				}
				if (shape.Count > 2) covered += Area(shape);
			}
			return covered > 0.0005f;
		}

		// Whether you can get out of the new shape where you couldn't before, or can't go where you could. Gives the spaces it's the fault of.
		static HashSet<Space> Leaks(List<Vector3> result, int old, List<Triangle> solid, List<Lid> lids, List<Space> spaces, Bounds size)
		{
			List<Triangle> now = new List<Triangle>(result.Count / 3);
			for (int i = 0; i + 2 < result.Count; i += 3) now.Add(new Triangle { A = result[i], B = result[i + 1], C = result[i + 2] });
			List<Triangle> made = now.GetRange(old / 3, now.Count - old / 3); // the new walls
			foreach (Lid lid in lids)
				if (lid.IsDoor)
					foreach (Triangle cover in lid.Cover)
					{
						now.Add(cover);
						now.Add(new Triangle { A = cover.A, B = cover.C, C = cover.B });
					}
			List<Vector3> eyes = new List<Vector3>();
			float far = size.size.magnitude + 1;
			for (int i = 0; i < 120 && eyes.Count < 9; ++i)
			{
				int k = i * 197 % 343; // all over the place
				Vector3 at = size.min + Vector3.Scale(size.size, new Vector3((k % 7 + 0.53f) / 7, (k / 7 % 7 + 0.51f) / 7, (k / 49 + 0.52f) / 7));
				int closed = 0;
				for (int ray = 0; ray < 30 && closed >= ray - 3; ++ray) if (IsHit(solid, at, at + Ray(ray, 30) * far)) ++closed;
				if (closed >= 26) eyes.Add(at); // with walls all around, whatever the walls themselves think is in and out
			}
			HashSet<Space> wrong = new HashSet<Space>();
			foreach (Vector3 eye in eyes)
				for (int i = 0; i < 150; ++i)
				{
					Vector3 way = Ray(i, 150), to = eye + way * far;
					float usual = Nearest(solid, eye, to), nearest = Nearest(made, eye, to);
					if (nearest < usual - 0.05f / far)
					{
						// a wall where there was none: this cabin's shape is too odd to tell in from out here
						foreach (Space space in spaces) if (Mathf.Abs(Leaves(space, eye, to) - nearest) < 0.005f / far) wrong.Add(space);
						continue;
					}
					if (usual > 1 || IsHit(now, eye, to)) continue;
					// it can slip through between two that meet
					Vector3 aside = Vector3.Cross(way, Mathf.Abs(way.y) > 0.8f ? Vector3.right : Vector3.up).normalized * 0.004f, over = Vector3.Cross(way, aside);
					if (IsHit(now, eye + aside, to + aside) || IsHit(now, eye + over, to + over) || IsHit(now, eye - aside - over, to - aside - over)) continue;
					Space last = null;
					float most = -1;
					foreach (Space space in spaces)
					{
						float leaves = Leaves(space, eye, to);
						if (leaves > most) { most = leaves; last = space; }
					}
					if (last != null) wrong.Add(last);
				}
			return wrong;
		}

		// One of a number of directions, all around
		static Vector3 Ray(int i, int of)
		{
			float y = 1 - 2 * (i + 0.5f) / of, around = i * 2.399963f, wide = Mathf.Sqrt(1 - y * y);
			return new Vector3(wide * Mathf.Cos(around), y, wide * Mathf.Sin(around));
		}

		static bool IsHit(List<Triangle> walls, Vector3 from, Vector3 to)
		{
			foreach (Triangle wall in walls) if (Field.Crossing(wall, from, to) > 0) return true; // (they only stop you from the front)
			return false;
		}

		static float Nearest(List<Triangle> walls, Vector3 from, Vector3 to)
		{
			float nearest = 2;
			foreach (Triangle wall in walls)
			{
				if (Field.Crossing(wall, from, to) <= 0) continue;
				Vector3 normal = Vector3.Cross(wall.B - wall.A, wall.C - wall.A);
				float down = Vector3.Dot(normal, to - from);
				if (down != 0) nearest = Mathf.Min(nearest, Vector3.Dot(normal, wall.A - from) / down);
			}
			return nearest;
		}

		// How far along the line it comes out of this space, or -1 if it isn't in it at all
		static float Leaves(Space space, Vector3 from, Vector3 to)
		{
			float first = 0, last = 1;
			foreach (Plane side in space.Sides)
			{
				float a = side.GetDistanceToPoint(from), b = side.GetDistanceToPoint(to);
				if (a > 0 && b > 0) return -1;
				if (a <= 0 && b <= 0) continue;
				if (a > 0) first = Mathf.Max(first, a / (a - b));
				else last = Mathf.Min(last, a / (a - b));
			}
			return first <= last ? last : -1;
		}

		// The height most of the floor is at
		static float FloorOf(List<Triangle> walls, Vector3 up, Bounds size)
		{
			Dictionary<int, Vector2> levels = new Dictionary<int, Vector2>();
			float middle = Vector3.Dot(size.center, up);
			foreach (Triangle wall in walls)
			{
				Vector3 cross = Vector3.Cross(wall.B - wall.A, wall.C - wall.A);
				float area = cross.magnitude / 2, high = Vector3.Dot(wall.A + wall.B + wall.C, up) / 3;
				if (area < 1e-5f || Mathf.Abs(Vector3.Dot(cross, up)) / 2 < area * 0.95f || high > middle) continue;
				int level = Mathf.RoundToInt(high / 0.05f);
				Vector2 now;
				levels.TryGetValue(level, out now);
				levels[level] = now + new Vector2(area, area * high);
			}
			Vector2 best = Vector2.zero;
			foreach (Vector2 level in levels.Values) if (level.x > best.x) best = level;
			return best.x < 0.25f ? float.MinValue : best.y / best.x;
		}

		// A little wider than the thing itself, on to where you can walk, and never into the floor
		static Space Grow(Space from, Vector3 up, float floor, Field walls, Bounds most, List<Lid> lids)
		{
			float low = float.MaxValue, high = float.MinValue;
			foreach (Vector3 corner in from.Corners) { low = Mathf.Min(low, Vector3.Dot(corner, up)); high = Mathf.Max(high, Vector3.Dot(corner, up)); }
			if (high < floor + 0.05f) return null;
			Space grown = new Space { IsStraight = from.IsStraight };
			for (int i = 0; i < from.Sides.Count; ++i)
			{
				Plane side = from.Sides[i];
				float more = Vector3.Dot(side.normal, up) < -0.5f ? (low > floor && low < floor + 0.15f ? 0.2f : 0) : Step(from, i, walls);
				grown.Sides.Add(new Plane(side.normal, side.distance - more));
			}
			if (floor > float.MinValue) grown.Sides.Add(new Plane(-up, floor));
			for (int k = 0; k < 3; ++k)
			{
				Vector3 axis = Vector3.zero;
				axis[k] = 1;
				grown.Sides.Add(new Plane(axis, -most.max[k]));
				grown.Sides.Add(new Plane(-axis, most.min[k]));
			}
			foreach (Lid lid in lids)
			{
				if (!IsAcross(lid, grown, 0.02f)) continue;
				if (Vector3.Dot(from.Around.center - lid.Middle, lid.Way) > 0) return null;
				float deep = 0; // its edge isn't always quite flat
				foreach (Triangle cover in lid.Cover) deep = Mathf.Max(deep, Vector3.Dot(lid.Middle - cover.A, lid.Way));
				grown.Sides.Add(new Plane(lid.Way, lid.Middle - lid.Way * (deep + 0.01f)));
			}
			// (the ones that don't touch it only cost time)
			for (int i = grown.Sides.Count - 1; i >= 0; --i) if (Face(grown, i).Count < 3) { bool isNeeded = false; foreach (Vector3 corner in CornersWithout(grown, i)) isNeeded |= grown.Sides[i].GetDistanceToPoint(corner) > 1e-4f; if (isNeeded) return null; grown.Sides.RemoveAt(i); }
			Settle(grown);
			if (grown.Corners.Length < 4) return null;
			Vector3 size = grown.Around.size;
			return Mathf.Min(size.x, Mathf.Min(size.y, size.z)) < 0.01f ? null : grown;
		}

		static List<Vector3> CornersWithout(Space space, int side)
		{
			Space less = new Space();
			less.Sides.AddRange(space.Sides);
			less.Sides.RemoveAt(side);
			List<Vector3> corners = new List<Vector3>();
			for (int i = 0; i < less.Sides.Count; ++i) corners.AddRange(Face(less, i));
			return corners;
		}

		// How far this side has to move before most of it is in the open
		static float Step(Space space, int side, Field walls)
		{
			List<Vector3> face = Face(space, side);
			if (face.Count < 3) return Spare;
			Vector3 middle = Vector3.zero;
			foreach (Vector3 corner in face) middle += corner / face.Count;
			for (float far = 0; far < Reach; far += 0.03f)
			{
				int open = 0, all = 0;
				for (int ring = 0; ring < 3; ++ring)
					foreach (Vector3 corner in face)
					{
						if (ring == 0 && all > 0) break;
						++all;
						if (walls.IsInside(Vector3.Lerp(middle, corner, ring * 0.42f) + space.Sides[side].normal * (far + 0.002f))) ++open;
					}
				if (open * 2 >= all) return far;
			}
			return Spare;
		}

		// Whether any of it isn't open already
		static bool Matters(Space space, Field walls)
		{
			foreach (Vector3 corner in space.Corners) if (!walls.IsInside(Vector3.Lerp(corner, space.Around.center, 0.02f))) return true;
			for (int i = 0; i < 27; ++i)
			{
				Vector3 at = space.Around.min + Vector3.Scale(space.Around.size, new Vector3(0.1f + i % 3 * 0.4f, 0.1f + i / 3 % 3 * 0.4f, 0.1f + i / 9 * 0.4f));
				bool isIn = true;
				foreach (Plane side in space.Sides) isIn &= side.GetDistanceToPoint(at) < 0;
				if (isIn && !walls.IsInside(at)) return true;
			}
			return false;
		}

		// Things next to each other count as one: fewer corners to get caught on, and it's done sooner
		static void Join(List<Space> spaces, List<Lid> lids)
		{
			for (bool again = true; again;)
			{
				again = false;
				for (int i = 0; i < spaces.Count; ++i)
					for (int k = spaces.Count - 1; k > i; --k)
					{
						Space a = spaces[i], b = spaces[k];
						if (!a.IsStraight || !b.IsStraight || a.Sides.Count != 6 || b.Sides.Count != 6) { if (Holds(a, b)) { spaces.RemoveAt(k); again = true; } continue; }
						Bounds both = a.Around;
						both.Encapsulate(b.Around);
						if (Volume(both) > (Volume(a.Around) + Volume(b.Around)) * 1.1f && !Holds(a, b) && !Holds(b, a)) continue;
						Space one = Box(both.center, both.extents, Quaternion.identity);
						if (!Holds(a, b) && !Holds(b, a) && lids.Exists(lid => IsAcross(lid, one, -0.002f))) continue;
						spaces[i] = one;
						spaces.RemoveAt(k);
						again = true;
					}
			}
		}

		static float Volume(Bounds box) { return box.size.x * box.size.y * box.size.z; }

		static bool Holds(Space big, Space small)
		{
			foreach (Plane side in big.Sides) foreach (Vector3 corner in small.Corners) if (side.GetDistanceToPoint(corner) > 1e-4f) return false;
			return true;
		}

		static void Add(List<Vector3> to, List<Vector3> shape)
		{
			for (int i = 2; i < shape.Count; ++i)
			{
				if (Vector3.Cross(shape[i - 1] - shape[0], shape[i] - shape[0]).sqrMagnitude < 1e-12f) continue;
				to.Add(shape[0]);
				to.Add(shape[i - 1]);
				to.Add(shape[i]);
			}
		}

		// A new wall, wherever it isn't in the open
		static void Close(List<Vector3> to, List<Vector3> shape, Vector3 facing, Field walls)
		{
			Vector3 low = Vector3.one * float.MaxValue, high = -low, middle = Vector3.zero;
			foreach (Vector3 corner in shape) { low = Vector3.Min(low, corner); high = Vector3.Max(high, corner); middle += corner / shape.Count; }
			Vector3 size = high - low;
			int way = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
			// just behind it: something that lies in the floor or the wall itself is closed already, twice doesn't hurt
			Vector3 behind = -facing * 0.004f;
			bool isOpen = walls.IsInside(middle + behind), isSame = true;
			foreach (Vector3 corner in shape) if (walls.IsInside(Vector3.Lerp(corner, middle, 0.03f) + behind) != isOpen) { isSame = false; break; }
			if (isSame && isOpen && size[way] <= Tile * 2) return;
			if (isSame && !isOpen && size[way] <= Tile * 2 || size[way] < Finest)
			{
				if (isOpen) return;
				if (Vector3.Dot(Vector3.Cross(shape[1] - shape[0], shape[2] - shape[0]), facing) < 0) shape.Reverse();
				Add(to, shape);
				return;
			}
			Vector3 axis = Vector3.zero;
			axis[way] = 1;
			Plane half = new Plane(axis, -(low[way] + high[way]) / 2);
			List<Vector3> one = Cut(shape, half, true), two = Cut(shape, half, false);
			if (one.Count > 2 && Area(one) > 1e-7f) Close(to, one, facing, walls);
			if (two.Count > 2 && Area(two) > 1e-7f) Close(to, two, facing, walls);
		}

		// ---- and back in the game ----

		void Finish(Work work)
		{
			Shape shape = work.Shape;
			if (shape.Collider == null || shape.Now != null && shape.Collider.sharedMesh != shape.Now && shape.Collider.sharedMesh != shape.Whole) return;
			Mesh old = shape.Now;
			if (work.Result == null) { shape.Collider.sharedMesh = shape.Whole; shape.Now = null; }
			else
			{
				Matrix4x4 back = work.ToRoom.inverse;
				Vector3[] points = new Vector3[work.Result.Count];
				int[] triangles = new int[points.Length];
				bool isMirrored = back.determinant < 0;
				for (int i = 0; i < points.Length; ++i) { points[i] = back.MultiplyPoint3x4(work.Result[i]); triangles[i] = i; }
				if (isMirrored) Array.Reverse(triangles);
				Mesh mesh = new Mesh { name = work.Shape.Whole.name };
				if (points.Length > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
				mesh.vertices = points;
				mesh.triangles = triangles;
				mesh.RecalculateBounds();
				shape.Collider.sharedMesh = shape.Now = mesh;
			}
			if (old != null) UnityEngine.Object.Destroy(old);
		}
	}
}
