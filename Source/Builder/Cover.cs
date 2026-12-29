using System;
using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// A piece of wall that was swapped for a copy of the wall next to it, and what it takes to swap it back
	public class Hole
	{
		public Matrix4x4 ToHatch; // from the cabin's space. Z points out of the cabin.
		public Region Area; // everything in here was taken out of the wall
		public Bounds Box { get; private set; }

		public void SetBox(Vector3 low, Vector3 high)
		{
			Bounds box = new Bounds();
			box.SetMinMax(low, high);
			Box = box;
			Area = Region.Of(box);
		}

		public GameObject Patch, Rest; // the new wall, and what was there before
		public readonly List<GameObject> Hidden = new List<GameObject>(); // rungs and lamps in the shaft behind it
		public readonly Dictionary<MeshFilter, Mesh> Seen = new Dictionary<MeshFilter, Mesh>();

		public void Show(bool isClosed)
		{
			if (Patch != null) Patch.SetActive(isClosed);
			if (Rest != null) Rest.SetActive(!isClosed);
			foreach (GameObject thing in Hidden) if (thing != null) thing.SetActive(!isClosed);
		}
	}

	// A shape with flat sides and no hollows: a box, or something cut out along an outline
	public class Region
	{
		public readonly List<Vector3> Normals = new List<Vector3>(); // pointing out of it
		public readonly List<float> Limits = new List<float>();

		public Region Side(Vector3 normal, float limit)
		{
			Normals.Add(normal);
			Limits.Add(limit);
			return this;
		}

		public static Region Of(Bounds box)
		{
			Region region = new Region();
			for (int axis = 0; axis < 3; ++axis)
			{
				Vector3 normal = Vector3.zero;
				normal[axis] = 1;
				region.Side(-normal, -box.min[axis]).Side(normal, box.max[axis]);
			}
			return region;
		}

		// Straight up and down along an outline. Outlines are x and z, anticlockwise as seen on paper.
		public static Region Prism(List<Vector2> outline, float low, float high)
		{
			Region region = new Region().Side(Vector3.down, -low).Side(Vector3.up, high);
			for (int i = 0; i < outline.Count; ++i)
			{
				Vector2 a = outline[i], b = outline[(i + 1) % outline.Count], along = (b - a).normalized, away = new Vector2(along.y, -along.x);
				if ((b - a).sqrMagnitude < 1e-9f) continue; // twice the same corner
				region.Side(new Vector3(away.x, 0, away.y), Vector2.Dot(away, a));
			}
			return region;
		}

		public float Outside(int side, Vector3 point) { return Vector3.Dot(Normals[side], point) - Limits[side]; }

		public bool Misses(Vector3 a, Vector3 b, Vector3 c)
		{
			for (int i = 0; i < Limits.Count; ++i) if (Outside(i, a) >= 0 && Outside(i, b) >= 0 && Outside(i, c) >= 0) return true;
			return false;
		}
	}

	// Closes the way to a hatch by carrying on the wall, floor or ceiling around it, like it had never been there.
	// Works by finding a stretch of wall nearby with the same outline, and putting a copy of it over the hole.
	public static class Cover
	{
		const int Kerbals = 16;
		const float Step = 0.025f, Same = 0.008f, Edge = 0.012f, Deepest = 0.65f; // a longer shaft is a room of its own

		struct Point
		{
			public Vector3 At, Normal;
			public Vector4 Tangent;
			public Vector2 Uv, Uv2;
			public Color Tint;

			public static Point Lerp(Point a, Point b, float f)
			{
				return new Point
				{
					At = Vector3.Lerp(a.At, b.At, f), Normal = Vector3.Lerp(a.Normal, b.Normal, f).normalized, Tangent = Vector4.Lerp(a.Tangent, b.Tangent, f),
					Uv = Vector2.Lerp(a.Uv, b.Uv, f), Uv2 = Vector2.Lerp(a.Uv2, b.Uv2, f), Tint = Color.Lerp(a.Tint, b.Tint, f)
				};
			}
		}

		// One wall model, read once
		class Source
		{
			public MeshFilter Filter;
			public Mesh Shape;
			public Material[] Materials;
			public Point[] Points;
			public int[][] Triangles;
			public bool HasUv2, HasTint, HasTangents, IsMirrored;
			public Matrix4x4 Matrix; // from the model's own space

			public Source(MeshFilter filter, Material[] materials, Matrix4x4 matrix) : this(filter.sharedMesh, materials, matrix) { Filter = filter; }

			public Source(Mesh mesh, Material[] materials, Matrix4x4 matrix)
			{
				Shape = mesh;
				Materials = materials;
				Matrix = matrix;
				IsMirrored = matrix.determinant < 0;
				Vector3[] at = mesh.vertices, normals = mesh.normals;
				Vector4[] tangents = mesh.tangents;
				Vector2[] uv = mesh.uv, uv2 = mesh.uv2;
				Color[] tint = mesh.colors;
				HasUv2 = uv2.Length == at.Length;
				HasTint = tint.Length == at.Length;
				HasTangents = tangents.Length == at.Length;
				Points = new Point[at.Length];
				for (int i = 0; i < at.Length; ++i)
				{
					Point point = new Point { At = matrix.MultiplyPoint3x4(at[i]), Tint = Color.white };
					if (normals.Length == at.Length) point.Normal = matrix.MultiplyVector(normals[i]).normalized;
					if (HasTangents)
					{
						Vector3 along = matrix.MultiplyVector(tangents[i]).normalized;
						point.Tangent = new Vector4(along.x, along.y, along.z, tangents[i].w);
					}
					if (uv.Length == at.Length) point.Uv = uv[i];
					if (HasUv2) point.Uv2 = uv2[i];
					if (HasTint) point.Tint = tint[i];
					Points[i] = point;
				}
				Triangles = new int[mesh.subMeshCount][];
				for (int s = 0; s < Triangles.Length; ++s) Triangles[s] = mesh.GetTopology(s) == MeshTopology.Triangles ? mesh.GetTriangles(s) : new int[0];
			}

			public Material MaterialOf(int s) { return Materials.Length == 0 ? null : Materials[Mathf.Min(s, Materials.Length - 1)]; }
		}

		// What you'd see looking straight at the wall from inside: how deep it is in every spot, and which paint
		class Map
		{
			public int Wide, High;
			public Vector2 Low;
			public float[] Depth;
			public Vector2[] Uv;
			public Material[] Paint;

			public Map(Vector2 middle, Vector2 half)
			{
				Wide = Mathf.CeilToInt(half.x * 2 / Step);
				High = Mathf.CeilToInt(half.y * 2 / Step);
				Low = middle - new Vector2(Wide, High) * Step / 2;
				Depth = new float[Wide * High];
				Uv = new Vector2[Depth.Length];
				Paint = new Material[Depth.Length];
				for (int i = 0; i < Depth.Length; ++i) Depth[i] = float.MaxValue;
			}

			public int IndexAt(Vector2 at)
			{
				int x = Mathf.FloorToInt((at.x - Low.x) / Step), y = Mathf.FloorToInt((at.y - Low.y) / Step);
				return x < 0 || y < 0 || x >= Wide || y >= High ? -1 : y * Wide + x;
			}

			public float DepthAt(Vector2 at) { int i = IndexAt(at); return i < 0 ? float.MaxValue : Depth[i]; }

			public Vector2 At(int x, int y) { return Low + new Vector2(x + 0.5f, y + 0.5f) * Step; }

			public void Draw(Source source, float start)
			{
				for (int s = 0; s < source.Triangles.Length; ++s)
				{
					int[] triangles = source.Triangles[s];
					Material material = source.MaterialOf(s);
					for (int t = 0; t + 2 < triangles.Length; t += 3)
					{
						Point a = source.Points[triangles[t]], b = source.Points[triangles[t + 1]], c = source.Points[triangles[t + 2]];
						Vector3 ab = b.At - a.At, ac = c.At - a.At;
						float det = ab.x * ac.y - ab.y * ac.x; // the same as which way it faces
						if (source.IsMirrored ? det < 1e-9f : det > -1e-9f) continue; // looks away from the cabin
						int x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.At.x, Mathf.Min(b.At.x, c.At.x)) - Low.x) / Step)), x1 = Mathf.Min(Wide - 1, Mathf.FloorToInt((Mathf.Max(a.At.x, Mathf.Max(b.At.x, c.At.x)) - Low.x) / Step));
						int y0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.At.y, Mathf.Min(b.At.y, c.At.y)) - Low.y) / Step)), y1 = Mathf.Min(High - 1, Mathf.FloorToInt((Mathf.Max(a.At.y, Mathf.Max(b.At.y, c.At.y)) - Low.y) / Step));
						for (int y = y0; y <= y1; ++y)
						{
							for (int x = x0; x <= x1; ++x)
							{
								Vector2 p = At(x, y) - (Vector2)a.At;
								float v = (p.x * ac.y - p.y * ac.x) / det, w = (ab.x * p.y - ab.y * p.x) / det;
								if (v < -1e-4f || w < -1e-4f || v + w > 1.0001f) continue;
								float depth = a.At.z + ab.z * v + ac.z * w;
								int i = y * Wide + x;
								if (depth < start || depth >= Depth[i]) continue;
								Depth[i] = depth;
								Uv[i] = a.Uv + (b.Uv - a.Uv) * v + (c.Uv - a.Uv) * w;
								Paint[i] = material;
							}
						}
					}
				}
			}
		}

		// The part to replace, and where the copy comes from, in squares of the map
		class Plan
		{
			public Map Map;
			public int X0, Y0, X1, Y1, ShiftX, ShiftY;
			public float Score;
		}

		public static string LastReport = ""; // for testing

		// Returns null if there's no wall nearby that would fit
		public static Hole Make(Room room, Room.HatchInfo hatch, Vector3 outward)
		{
			LastReport = "";
			Transform root = room.Root;
			Vector3 center = root.InverseTransformPoint(hatch.Prop.position), up = Mathf.Abs(Vector3.Dot(outward, room.Up)) > 0.9f ? room.Front : room.Up;
			Matrix4x4 toHatch = Matrix4x4.TRS(center, Quaternion.LookRotation(outward, up), Vector3.one).inverse;
			Bounds size;
			if (!WallPatch.Measure(root, hatch, toHatch, out size)) return null;

			HashSet<Transform> loose = new HashSet<Transform>();
			foreach (Item item in room.Items) if (item.IsStock && item.Body != null && (item.HasMoved || item.Gone)) loose.Add(item.Body);
			Vector2 middle = size.center, half = (Vector2)size.extents + Vector2.one * 0.3f + new Vector2(1.3f, 1.3f);
			Bounds near = new Bounds(new Vector3(middle.x, middle.y, -0.4f), new Vector3(half.x * 2 + 0.1f, half.y * 2 + 0.1f, 2.4f));
			List<Source> sources = new List<Source>();
			foreach (MeshRenderer renderer in room.WallRenderers())
			{
				if (loose.Contains(renderer.transform)) continue;
				MeshFilter filter = renderer.GetComponent<MeshFilter>();
				Matrix4x4 matrix = toHatch * root.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
				if (near.Intersects(WallPatch.Transformed(filter.sharedMesh.bounds, matrix))) sources.Add(new Source(filter, renderer.sharedMaterials, matrix));
			}
			if (sources.Count == 0) return null;

			List<Vector3> otherHatches = new List<Vector3>();
			foreach (Room.HatchInfo other in room.Hatches) if (other != hatch && other.Prop != null) otherHatches.Add(toHatch.MultiplyPoint3x4(root.InverseTransformPoint(other.Prop.position)));

			// from how far inside to look: past the end of the shaft, but not from behind the furniture
			Plan best = null;
			float bestStart = 0, room0 = Opposite(sources, middle);
			foreach (float start in new[] { -1.1f, -0.8f, -0.5f, -0.25f })
			{
				if (start < -room0 * 0.8f) continue;
				Map map = new Map(middle, half);
				foreach (Source source in sources) map.Draw(source, start);
				Plan plan = FindPlan(map, middle, size, otherHatches);
				if (plan == null || (best != null && plan.Score > best.Score - 0.05f)) continue;
				best = plan;
				bestStart = start;
			}
			if (best == null)
			{
				LastReport += " no match";
				return Plate(room, hatch, toHatch, sources, middle, size, half, 0.3f) ?? Plug(room, hatch, toHatch, sources, middle, size, half) ?? Plate(room, hatch, toHatch, sources, middle, size, half, 9);
			}
			LastReport += " score " + best.Score.ToString("0.000") + " start " + bestStart + " shift " + (best.ShiftX * Step).ToString("0.00") + "," + (best.ShiftY * Step).ToString("0.00");
			return Build(room, hatch, toHatch, best, bestStart, sources);
		}

		// For a hatch in a wall that isn't like anything nearby, often in a shallow recess: a plate right behind the opening it leaves,
		// so the wall around it covers its edges. Nothing sticks out into the cabin, and the recess stays what it was.
		static Hole Plate(Room room, Room.HatchInfo hatch, Matrix4x4 toHatch, List<Source> sources, Vector2 middle, Bounds size, Vector2 half, float deepest)
		{
			bool isUpright = Mathf.Abs(Vector3.Dot(hatch.Outward(room), room.Up)) < 0.5f;
			foreach (float start in new[] { -1.1f, -0.8f, -0.5f, -0.25f })
			{
				Map map = new Map(middle, half);
				foreach (Source source in sources) map.Draw(source, start);

				// what's right next to the hatch, and further away
				List<float> next = new List<float>(), wall = new List<float>();
				int all = 0;
				for (int y = 0; y < map.High; ++y)
				{
					for (int x = 0; x < map.Wide; ++x)
					{
						Vector2 at = map.At(x, y) - middle;
						float far = Mathf.Max(Mathf.Abs(at.x) - size.extents.x, Mathf.Abs(at.y) - size.extents.y), depth = map.Depth[y * map.Wide + x];
						bool isUnderFloor = isUpright && at.y < -size.extents.y && depth >= 0.4f; // looking straight ahead you see nothing of a floor
						if (far > 0 && far < 0.045f && !isUnderFloor) { ++all; if (depth < 0.4f) next.Add(depth); }
						if (far > 0.15f && far < 0.3f && depth < 0.4f) wall.Add(depth);
					}
				}
				if (all == 0 || wall.Count < 8) continue;
				next.Sort();
				wall.Sort();
				LastReport += " next " + (next.Count * 100 / all) + "%" + (next.Count == 0 ? "" : " " + next[next.Count / 10].ToString("0.00") + ".." + next[next.Count * 9 / 10].ToString("0.00")) + " wall " + wall[wall.Count / 2].ToString("0.00");
				if (next.Count < all * 0.8f) continue;
				float floor = next[next.Count * 9 / 10], usual = wall[wall.Count / 2];
				if (floor < -Deepest || floor > 0.3f || floor - usual > deepest) continue;

				// as wide as it can be with something in front of its edge everywhere
				// some walls have a strip in them that lies a bit deeper
				float deepestEdge = floor;
				foreach (float margin in new[] { 0.01f, 0.04f, 0.07f })
				{
					foreach (Vector2 edge in Rounded((Vector2)size.extents + Vector2.one * margin, 0.1f, 12))
					{
						for (float slide = 0; slide <= 1; slide += 0.2f)
						{
							float depth = map.DepthAt(middle + edge * (1 - 0.02f * slide));
							if (depth < floor + 0.08f) deepestEdge = Mathf.Max(deepestEdge, depth);
						}
					}
				}
				foreach (float depth in next) if (depth < floor + 0.08f) deepestEdge = Mathf.Max(deepestEdge, depth);
				float front = deepestEdge + 0.004f, more = 0;
				bool isCovered = false;
				foreach (float margin in new[] { 0.07f, 0.05f, 0.035f, 0.02f, 0.01f })
				{
					int hidden = 0, count = 0;
					foreach (Vector2 edge in Rounded((Vector2)size.extents + Vector2.one * margin, 0.1f, 12)) { ++count; float depth = map.DepthAt(middle + edge); if (depth < front + 0.002f || (isUpright && edge.y < -size.extents.y && depth >= 0.4f)) ++hidden; }
					if (hidden < count * 0.9f) continue;
					more = margin;
					isCovered = true;
					break;
				}
				if (!isCovered) continue;

				// the paint around it
				Dictionary<Material, List<Vector2>> spots = new Dictionary<Material, List<Vector2>>();
				Material paint = null;
				foreach (Vector2 edge in Rounded((Vector2)size.extents + Vector2.one * 0.05f, 0.1f, 12))
				{
					for (float far = 0; far < 0.3f; far += 0.03f)
					{
						int i = map.IndexAt(middle + edge + edge.normalized * far);
						if (i < 0 || map.Paint[i] == null) continue;
						List<Vector2> own;
						if (!spots.TryGetValue(map.Paint[i], out own)) spots.Add(map.Paint[i], own = new List<Vector2>());
						own.Add(map.Uv[i]);
						if (paint == null || own.Count > spots[paint].Count) paint = map.Paint[i];
					}
				}
				if (paint == null) continue;
				Vector2 spot = WallPatch.MostOrdinary(paint, spots[paint]), extents = (Vector2)size.extents + Vector2.one * more, low = middle - (Vector2)size.extents + Vector2.one * 0.02f, high = middle + (Vector2)size.extents - Vector2.one * 0.02f;

				// flat along the edge, with a raised part in the middle
				Pile pile = new Pile();
				List<Vector2> rim = Rounded(extents, 0.1f, 6), foot = Rounded((Vector2)size.extents - Vector2.one * 0.07f, 0.08f, 6), top = Rounded((Vector2)size.extents - Vector2.one * 0.085f, 0.07f, 6);
				const float raised = 0.014f;
				for (int i = 0; i < rim.Count; ++i)
				{
					int j = (i + 1) % rim.Count;
					Vector3 slant = ((Vector3)(top[i] + top[j]).normalized + Vector3.back).normalized;
					pile.Add(paint, spot, Vector3.back, At(middle, foot[i], front), At(middle, foot[j], front), At(middle, rim[j], front), At(middle, rim[i], front));
					pile.Add(paint, spot, slant, At(middle, top[i], front - raised), At(middle, top[j], front - raised), At(middle, foot[j], front), At(middle, foot[i], front));
					pile.Add(paint, spot, Vector3.back, At(middle, Vector2.zero, front - raised), At(middle, top[j], front - raised), At(middle, top[i], front - raised));
				}
				Hole hole = new Hole { ToHatch = toHatch };
				hole.SetBox(new Vector3(low.x, low.y, front - 0.12f), new Vector3(high.x, high.y, front - raised - 0.003f));
				hole.Patch = pile.MakeObject("InteriorBuilder patch", room, toHatch);
				hole.Patch.AddComponent<PieceTag>();
				Block(hole.Patch, new Vector3(middle.x, middle.y, front + 0.05f), new Vector3(extents.x * 2, extents.y * 2, 0.1f));
				HideInside(room, hatch, hole);
				hole.SetBox(new Vector3(middle.x - 0.05f, middle.y - 0.05f, front - raised - 0.01f), new Vector3(middle.x + 0.05f, middle.y + 0.05f, front - raised - 0.003f)); // it's behind the wall, so nothing has to go for it
				LastReport += " plate " + (extents * 2).ToString("0.00") + " at " + front.ToString("0.00");
				hole.Show(true);
				return hole;
			}
			return null;
		}

		static Vector3 At(Vector2 middle, Vector2 at, float depth) { return new Vector3(middle.x + at.x, middle.y + at.y, depth); }

		// A box with round corners, anticlockwise from the right
		static List<Vector2> Rounded(Vector2 extents, float corner, int steps)
		{
			corner = Mathf.Min(corner, Mathf.Min(extents.x, extents.y) * 0.9f);
			List<Vector2> outline = new List<Vector2>();
			for (int side = 0; side < 4; ++side)
			{
				Vector2 middle = new Vector2((side == 0 || side == 3 ? 1 : -1) * (extents.x - corner), (side < 2 ? 1 : -1) * (extents.y - corner));
				for (int i = 0; i <= steps; ++i)
				{
					float angle = (side + i / (float)steps) * Mathf.PI / 2;
					outline.Add(middle + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * corner);
				}
			}
			return outline;
		}

		// For a hatch at the end of a shaft with nothing to copy nearby: a plain panel where the shaft meets the wall
		static Hole Plug(Room room, Room.HatchInfo hatch, Matrix4x4 toHatch, List<Source> sources, Vector2 middle, Bounds size, Vector2 half)
		{
			foreach (float start in new[] { -1.1f, -0.8f, -0.5f, -0.25f })
			{
				Map map = new Map(middle, half);
				foreach (Source source in sources) map.Draw(source, start);
				List<float> around = new List<float>(), inside = new List<float>();
				for (int y = 0; y < map.High; ++y)
				{
					for (int x = 0; x < map.Wide; ++x)
					{
						Vector2 at = map.At(x, y) - middle;
						float far = Mathf.Max(Mathf.Abs(at.x) - size.extents.x, Mathf.Abs(at.y) - size.extents.y), depth = map.Depth[y * map.Wide + x];
						if (far > 0.06f && far < 0.16f) around.Add(depth); else if (far < -0.08f) inside.Add(depth);
					}
				}
				if (around.Count < 8 || inside.Count < 4) continue;
				around.Sort();
				inside.Sort();
				float wall = around[around.Count / 2], low = around[around.Count / 4], high = around[around.Count * 3 / 4];
				if (wall > -0.1f || wall < -Deepest || high - low > 0.06f || inside[inside.Count / 2] - wall < 0.08f) continue;

				// where the wall starts, all the way around
				List<float> reach = new List<float>();
				float right = 0, top = 0;
				for (int i = 0; i < 72; ++i)
				{
					Vector2 way = new Vector2(Mathf.Cos(i * Mathf.PI / 36), Mathf.Sin(i * Mathf.PI / 36));
					float far = 0.08f;
					for (; far < half.magnitude; far += 0.01f) if (Mathf.Abs(map.DepthAt(middle + way * far) - wall) < 0.04f && Mathf.Abs(map.DepthAt(middle + way * (far + 0.03f)) - wall) < 0.04f) break;
					reach.Add(far);
				}
				List<float> sorted = new List<float>(reach);
				sorted.Sort();
				float usual = sorted[36];
				bool isRound = sorted[6] > usual * 0.86f && sorted[66] < usual * 1.14f;
				for (int i = 0; i < 72; ++i)
				{
					float far = Mathf.Min(reach[i], usual * 1.45f);
					right = Mathf.Max(right, Mathf.Abs(Mathf.Cos(i * Mathf.PI / 36)) * far);
					top = Mathf.Max(top, Mathf.Abs(Mathf.Sin(i * Mathf.PI / 36)) * far);
				}
				if (right > size.extents.x + 0.35f || top > size.extents.y + 0.35f) continue;

				List<Vector2> outline = new List<Vector2>();
				if (isRound) for (int i = 0; i < 48; ++i) outline.Add(new Vector2(Mathf.Cos(i * Mathf.PI / 24), Mathf.Sin(i * Mathf.PI / 24)) * (sorted[68] + 0.025f));
				else
				{
					right += 0.02f;
					top += 0.02f;
					float corner = Mathf.Min(right, top) * 0.16f;
					foreach (Vector2 c in new[] { new Vector2(1, 1), new Vector2(-1, 1), new Vector2(-1, -1), new Vector2(1, -1) })
					{
						Vector2 one = new Vector2(c.x * right, c.y * (top - corner)), two = new Vector2(c.x * (right - corner), c.y * top);
						bool isFirst = c.x * c.y > 0;
						outline.Add(isFirst ? one : two);
						outline.Add(isFirst ? two : one);
					}
				}

				// it should only close the opening, not hide a control panel next to it
				int all = 0, taken = 0;
				for (float y = -top; y <= top; y += Step)
				{
					for (float x = -right; x <= right; x += Step)
					{
						if (isRound && new Vector2(x, y).magnitude > right) continue;
						++all;
						if (map.DepthAt(middle + new Vector2(x, y)) < wall + 0.02f) ++taken;
					}
				}
				LastReport += " wall " + (taken * 100 / Mathf.Max(1, all)) + "%";
				if (taken > all * 0.35f) continue;

				float front = wall;
				Dictionary<Material, List<Vector2>> spots = new Dictionary<Material, List<Vector2>>();
				Material paint = null;
				foreach (Vector2 edge in outline)
				{
					front = Mathf.Min(front, map.DepthAt(middle + edge) > wall - 0.05f ? map.DepthAt(middle + edge) : wall);
					for (float more = 0.02f; more < 0.2f; more += 0.03f)
					{
						int i = map.IndexAt(middle + edge + edge.normalized * more);
						if (i < 0 || map.Paint[i] == null) continue;
						List<Vector2> own;
						if (!spots.TryGetValue(map.Paint[i], out own)) spots.Add(map.Paint[i], own = new List<Vector2>());
						own.Add(map.Uv[i]);
						if (paint == null || own.Count > spots[paint].Count) paint = map.Paint[i];
					}
				}
				if (paint == null) continue;
				Vector2 spot = WallPatch.MostOrdinary(paint, spots[paint]);

				Hole hole = new Hole { ToHatch = toHatch };
				hole.SetBox(new Vector3(middle.x - right, middle.y - top, front - 0.12f), new Vector3(middle.x + right, middle.y + top, front - 0.003f));
				hole.Patch = Panel(room, toHatch, middle, outline, front - 0.004f, paint, spot);
				Block(hole.Patch, new Vector3(middle.x, middle.y, wall + 0.05f), new Vector3(right * 2, top * 2, 0.1f));
				HideInside(room, hatch, hole);
				LastReport += " panel " + (isRound ? "round " : "square ") + (right * 2).ToString("0.00") + " x " + (top * 2).ToString("0.00") + " at " + front.ToString("0.00");
				hole.Show(true);
				return hole;
			}
			return null;
		}

		static GameObject Panel(Room room, Matrix4x4 toHatch, Vector2 middle, List<Vector2> outline, float depth, Material paint, Vector2 spot)
		{
			Pile pile = new Pile();
			// a thin edge as well, so it doesn't float
			for (int i = 0; i < outline.Count; ++i)
			{
				Vector2 a = middle + outline[i], b = middle + outline[(i + 1) % outline.Count], away = (outline[i] + outline[(i + 1) % outline.Count]).normalized;
				pile.Add(paint, spot, Vector3.back, new Vector3(middle.x, middle.y, depth), new Vector3(b.x, b.y, depth), new Vector3(a.x, a.y, depth));
				pile.Add(paint, spot, away, new Vector3(a.x, a.y, depth), new Vector3(b.x, b.y, depth), new Vector3(b.x, b.y, depth + 0.05f), new Vector3(a.x, a.y, depth + 0.05f));
			}
			GameObject made = pile.MakeObject("InteriorBuilder patch", room, toHatch);
			made.AddComponent<PieceTag>();
			return made;
		}

		// Nobody walks through it
		static void Block(GameObject patch, Vector3 center, Vector3 size)
		{
			GameObject block = new GameObject("InteriorBuilder patch block") { layer = Kerbals };
			block.transform.SetParent(patch.transform, false);
			BoxCollider box = block.AddComponent<BoxCollider>();
			box.center = center;
			box.size = size;
		}

		// Cuts a shape out of the walls, in the cabin's own space
		public static Hole Remove(Room room, Region area)
		{
			Hole hole = new Hole { ToHatch = Matrix4x4.identity, Area = area };
			foreach (MeshRenderer renderer in new List<MeshRenderer>(room.WallRenderers()))
			{
				if (!renderer.name.StartsWith("InteriorBuilder", StringComparison.Ordinal)) CutAgain(room, hole, renderer.GetComponent<MeshFilter>());
			}
			return hole;
		}

		// Just out of this one
		public static void Remove(Room room, Region area, MeshRenderer from)
		{
			MeshFilter filter = from.GetComponent<MeshFilter>();
			Mesh cut = Cut(new Source(filter, from.sharedMaterials, room.Root.worldToLocalMatrix * from.transform.localToWorldMatrix), area, null);
			if (cut != null) filter.sharedMesh = cut;
		}

		// The same for something you bump into
		public static void Remove(Room room, Region area, MeshCollider solid)
		{
			if (solid.sharedMesh == null || !solid.sharedMesh.isReadable) return;
			Source source = new Source(solid.sharedMesh, new Material[0], room.Root.worldToLocalMatrix * solid.transform.localToWorldMatrix);
			Mesh cut = Cut(source, area, null);
			if (cut != null) solid.sharedMesh = cut;
		}

		// A copy of just the part of a model inside a shape, as an object of its own
		public static GameObject Copy(Room room, MeshRenderer renderer, Region area, string name)
		{
			Source source = new Source(renderer.GetComponent<MeshFilter>(), renderer.sharedMaterials, room.Root.worldToLocalMatrix * renderer.transform.localToWorldMatrix);
			Pile pile = new Pile();
			pile.AddInside(source, area, Vector2.zero);
			return pile.IsEmpty ? null : pile.MakeObject(name, room, Matrix4x4.identity);
		}

		// Handles and the like that belong to the wall model and would stick out of a closed hatch
		public static Hole Clear(Room room, GameObject patch)
		{
			MeshFilter shape = patch == null ? null : patch.GetComponent<MeshFilter>();
			if (shape == null || shape.sharedMesh == null) return null;
			Matrix4x4 toPatch = patch.transform.worldToLocalMatrix * room.Root.localToWorldMatrix;
			Bounds bounds = shape.sharedMesh.bounds;
			Vector3 half = bounds.extents * 0.75f;
			Hole hole = new Hole { ToHatch = toPatch };
			hole.SetBox(new Vector3(bounds.center.x - half.x, bounds.center.y - half.y, bounds.min.z - 0.1f), new Vector3(bounds.center.x + half.x, bounds.center.y + half.y, bounds.min.z - 0.001f));
			Pile rest = new Pile();
			foreach (MeshRenderer renderer in new List<MeshRenderer>(room.WallRenderers()))
			{
				MeshFilter filter = renderer.GetComponent<MeshFilter>();
				Matrix4x4 matrix = toPatch * room.Root.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
				Bounds own = WallPatch.Transformed(filter.sharedMesh.bounds, matrix);
				if (!hole.Box.Intersects(own)) continue;
				Item item = room.ItemWith(filter.transform);
				if (item != null)
				{
					if (item.IsStock && !item.HasMoved && item.Seats.Count == 0 && hole.Box.Contains(new Vector3(own.center.x, own.center.y, hole.Box.center.z)) && Mathf.Max(own.size.x, own.size.y) < Mathf.Max(half.x, half.y) * 2 && own.size.z < 0.4f && own.min.z > bounds.min.z - 0.25f) Hide(hole, item.Body.gameObject);
					continue;
				}
				Source source = new Source(filter, renderer.sharedMaterials, matrix);
				Mesh cut = Cut(source, hole.Area, rest);
				if (cut == null) continue;
				room.Swap(filter, cut);
				hole.Seen[filter] = cut;
			}
			if (!rest.IsEmpty)
			{
				hole.Rest = rest.MakeObject("InteriorBuilder rest", room, toPatch);
				hole.Rest.AddComponent<PieceTag>();
			}
			hole.Show(true);
			return hole;
		}

		// How far away the other side of the cabin is
		static float Opposite(List<Source> sources, Vector2 at)
		{
			float furthest = 0.6f;
			foreach (Source source in sources)
			{
				foreach (int[] triangles in source.Triangles)
				{
					for (int t = 0; t + 2 < triangles.Length; t += 3)
					{
						Vector3 a = source.Points[triangles[t]].At, ab = source.Points[triangles[t + 1]].At - a, ac = source.Points[triangles[t + 2]].At - a;
						float det = ab.x * ac.y - ab.y * ac.x;
						if (source.IsMirrored ? det > -1e-9f : det < 1e-9f) continue;
						Vector2 p = at - (Vector2)a;
						float v = (p.x * ac.y - p.y * ac.x) / det, w = (ab.x * p.y - ab.y * p.x) / det;
						if (v >= 0 && w >= 0 && v + w <= 1) furthest = Mathf.Max(furthest, -(a.z + ab.z * v + ac.z * w));
					}
				}
			}
			return furthest;
		}

		static Plan FindPlan(Map map, Vector2 middle, Bounds size, List<Vector3> otherHatches)
		{
			int cx = Mathf.Clamp((int)((middle.x - map.Low.x) / Step), 0, map.Wide - 1), cy = Mathf.Clamp((int)((middle.y - map.Low.y) / Step), 0, map.High - 1);
			int hatchWide = Mathf.CeilToInt(size.size.x / Step), hatchHigh = Mathf.CeilToInt(size.size.y / Step), most = Mathf.CeilToInt(0.75f / Step);
			Plan best = null;
			bool[] differs = new bool[map.Depth.Length], seen = new bool[map.Depth.Length];
			Stack<int> open = new Stack<int>();
			for (int axis = 0; axis < 2; ++axis)
			{
				int from = Mathf.Max(6, (axis == 0 ? hatchWide : hatchHigh) / 2), to = (axis == 0 ? map.Wide : map.High) - 4;
				for (int far = from; far < to; ++far)
				{
					for (int side = -1; side <= 1; side += 2)
					{
						int sx = axis == 0 ? far * side : 0, sy = axis == 1 ? far * side : 0;
						if (best != null && far * Step * 0.06f >= best.Score) continue;
						Compare(map, sx, sy, differs);

						// everything around the middle that isn't like the wall over there
						Array.Clear(seen, 0, seen.Length);
						open.Clear();
						int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
						for (int y = cy - hatchHigh / 4; y <= cy + hatchHigh / 4; ++y) for (int x = cx - hatchWide / 4; x <= cx + hatchWide / 4; ++x) Visit(map, x, y, differs, seen, open);
						bool fits = open.Count > 0;
						while (open.Count > 0 && fits)
						{
							int i = open.Pop(), x = i % map.Wide, y = i / map.Wide;
							x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y);
							fits = x1 - x0 < hatchWide + most && y1 - y0 < hatchHigh + most && x0 > 4 && y0 > 4 && x1 < map.Wide - 5 && y1 < map.High - 5;
							for (int dy = -2; dy <= 2; ++dy) for (int dx = -2; dx <= 2; ++dx) Visit(map, x + dx, y + dy, differs, seen, open);
						}
						if (!fits || (axis == 0 ? x1 - x0 : y1 - y0) + 2 > far) continue;
						--x0; --y0; ++x1; ++y1;
						if (x0 + sx < 1 || y0 + sy < 1 || x1 + sx > map.Wide - 2 || y1 + sy > map.High - 2) continue;
						if (HasHatch(map, x0 + sx, y0 + sy, x1 + sx, y1 + sy, otherHatches)) continue;

						float score = Judge(map, x0, y0, x1, y1, sx, sy);
						if (score > 0.2f) continue;
						score += far * Step * 0.06f; // rather from close by
						if (map.Depth[((y0 + y1) / 2 + sy) * map.Wide + (x0 + x1) / 2 + sx] < -Deepest) continue;
						if (best == null || score < best.Score) best = new Plan { Map = map, X0 = x0, Y0 = y0, X1 = x1, Y1 = y1, ShiftX = sx, ShiftY = sy, Score = score };
					}
				}
			}
			return best;
		}

		static void Visit(Map map, int x, int y, bool[] differs, bool[] seen, Stack<int> open)
		{
			if (x < 0 || y < 0 || x >= map.Wide || y >= map.High) return;
			int i = y * map.Wide + x;
			if (seen[i] || !differs[i]) return;
			seen[i] = true;
			open.Push(i);
		}

		static void Compare(Map map, int sx, int sy, bool[] differs)
		{
			for (int y = 0; y < map.High; ++y)
			{
				for (int x = 0; x < map.Wide; ++x)
				{
					int ox = x + sx, oy = y + sy, i = y * map.Wide + x;
					if (ox < 0 || oy < 0 || ox >= map.Wide || oy >= map.High) { differs[i] = false; continue; }
					float here = map.Depth[i], there = map.Depth[oy * map.Wide + ox];
					differs[i] = here == float.MaxValue || there == float.MaxValue || Mathf.Abs(here - there) > Same;
				}
			}
		}

		static bool HasHatch(Map map, int x0, int y0, int x1, int y1, List<Vector3> hatches)
		{
			Vector2 low = map.At(x0, y0) - Vector2.one * 0.2f, high = map.At(x1, y1) + Vector2.one * 0.2f;
			foreach (Vector3 at in hatches) if (Mathf.Abs(at.z) < 0.7f && at.x > low.x && at.x < high.x && at.y > low.y && at.y < high.y) return true;
			return false;
		}

		// How well the copy meets the wall around it: 0 is perfect
		static float Judge(Map map, int x0, int y0, int x1, int y1, int sx, int sy)
		{
			int count = 0, bad = 0;
			float steps = 0, paint = 0;
			Dictionary<Material, List<Vector2>> here = new Dictionary<Material, List<Vector2>>(), there = new Dictionary<Material, List<Vector2>>();
			for (int y = y0 - 2; y <= y1 + 2; ++y)
			{
				for (int x = x0 - 2; x <= x1 + 2; ++x)
				{
					if (x >= x0 && x <= x1 && y >= y0 && y <= y1) continue;
					int i = y * map.Wide + x, j = (y + sy) * map.Wide + x + sx;
					if (x < 0 || y < 0 || x >= map.Wide || y >= map.High || x + sx < 0 || y + sy < 0 || x + sx >= map.Wide || y + sy >= map.High) return 9;
					++count;
					float a = map.Depth[i], b = map.Depth[j];
					if (a == float.MaxValue || b == float.MaxValue || Mathf.Abs(a - b) > Same) { ++bad; continue; }
					steps += Mathf.Abs(a - b);
					if (map.Paint[i] != map.Paint[j]) { paint += 0.3f; continue; }
					if (map.Paint[i] == null) continue;
					List<Vector2> own;
					if (!here.TryGetValue(map.Paint[i], out own)) { here.Add(map.Paint[i], own = new List<Vector2>()); there.Add(map.Paint[i], new List<Vector2>()); }
					own.Add(map.Uv[i]);
					there[map.Paint[i]].Add(map.Uv[j]);
				}
			}
			if (bad > count * 0.12f) return 9;
			// nothing missing in the copy itself
			for (int y = y0; y <= y1; ++y) for (int x = x0; x <= x1; ++x) if (map.Depth[(y + sy) * map.Wide + x + sx] == float.MaxValue) return 9;
			foreach (KeyValuePair<Material, List<Vector2>> pair in here)
			{
				Color[] one = Pictures.Sample(pair.Key, pair.Value), two = Pictures.Sample(pair.Key, there[pair.Key]);
				if (one == null || two == null) continue;
				for (int i = 0; i < one.Length; ++i) paint += Mathf.Min(0.6f, Mathf.Abs(one[i].r - two[i].r) + Mathf.Abs(one[i].g - two[i].g) + Mathf.Abs(one[i].b - two[i].b));
			}
			return bad * 1.5f / count + steps * 12 / count + paint / count;
		}

		// ---- doing it ----

		static Hole Build(Room room, Room.HatchInfo hatch, Matrix4x4 toHatch, Plan plan, float start, List<Source> sources)
		{
			Map map = plan.Map;
			Vector2 low = map.At(plan.X0, plan.Y0) - Vector2.one * (Step / 2 + Edge), high = map.At(plan.X1, plan.Y1) + Vector2.one * (Step / 2 + Edge), shift = new Vector2(plan.ShiftX, plan.ShiftY) * Step;
			float nearest = float.MaxValue, furthest = float.MinValue;
			List<float> depths = new List<float>();
			for (int y = plan.Y0 - 1; y <= plan.Y1 + 1; ++y)
			{
				for (int x = plan.X0 - 1; x <= plan.X1 + 1; ++x)
				{
					float depth = map.Depth[(y + plan.ShiftY) * map.Wide + x + plan.ShiftX];
					if (depth == float.MaxValue) continue;
					nearest = Mathf.Min(nearest, depth);
					furthest = Mathf.Max(furthest, depth);
					depths.Add(depth);
				}
			}
			depths.Sort();
			float usual = depths[depths.Count / 2];

			Hole hole = new Hole { ToHatch = toHatch };
			hole.SetBox(new Vector3(low.x, low.y, Mathf.Max(start, nearest - 0.12f)), new Vector3(high.x, high.y, furthest + 0.03f));

			// the copy
			Bounds from = new Bounds();
			from.SetMinMax(new Vector3(low.x + shift.x, low.y + shift.y, nearest - 0.01f), new Vector3(high.x + shift.x, high.y + shift.y, furthest + 0.03f));
			Pile copy = new Pile();
			foreach (Source source in sources) copy.AddInside(source, Region.Of(from), -shift);
			if (copy.IsEmpty) return null;
			hole.Patch = copy.MakeObject("InteriorBuilder patch", room, toHatch);
			hole.Patch.AddComponent<PieceTag>();

			Block(hole.Patch, new Vector3((low.x + high.x) / 2, (low.y + high.y) / 2, usual + 0.05f), new Vector3(high.x - low.x, high.y - low.y, 0.1f));

			// what was there before
			HideInside(room, hatch, hole);
			Pile rest = new Pile();
			foreach (Source source in sources)
			{
				if (!Tree.IsOn(source.Filter.transform, room.Root) || room.ItemWith(source.Filter.transform) != null) continue;
				Mesh cut = Cut(source, hole.Area, rest);
				if (cut == null) continue;
				room.Swap(source.Filter, cut);
				hole.Seen[source.Filter] = cut;
			}
			if (!rest.IsEmpty)
			{
				hole.Rest = rest.MakeObject("InteriorBuilder rest", room, toHatch);
				hole.Rest.AddComponent<PieceTag>();
			}
			LastReport += " size " + (high - low).ToString("0.00") + " depth " + usual.ToString("0.00");
			hole.Show(true);
			return hole;
		}

		// Loose things in the shaft: rungs, lamps, and the places FreeIva lets you hold on to
		static void HideInside(Room room, Room.HatchInfo hatch, Hole hole)
		{
			Bounds shaft = new Bounds();
			shaft.SetMinMax(hole.Box.min - new Vector3(0.02f, 0.02f, 0), new Vector3(hole.Box.max.x + 0.02f, hole.Box.max.y + 0.02f, Mathf.Max(hole.Box.max.z, 0.35f)));
			foreach (Item item in room.Items)
			{
				if (!item.IsStock || item.Gone || item.HasMoved || item.Body == null || item.Seats.Count > 0) continue;
				Bounds bounds = WallPatch.Transformed(item.Bounds, hole.ToHatch * room.Root.worldToLocalMatrix * item.Body.localToWorldMatrix);
				if (shaft.Contains(bounds.min) && shaft.Contains(bounds.max)) Hide(hole, item.Body.gameObject);
			}
			foreach (InternalProp prop in room.Model.props)
			{
				if (prop == null || prop.transform == hatch.Prop || prop.GetComponent<PlacedTag>() != null || prop.GetComponent<FreeIva.FreeIvaHatch>() != null) continue;
				if (shaft.Contains(hole.ToHatch.MultiplyPoint3x4(room.Root.InverseTransformPoint(prop.transform.position))) && !HasLooks(prop)) Hide(hole, prop.gameObject);
			}
		}

		static bool HasLooks(InternalProp prop)
		{
			foreach (Renderer renderer in Tree.Under<Renderer>(prop.transform)) if (renderer.enabled) return true;
			return false;
		}

		static void Hide(Hole hole, GameObject thing) { if (thing.activeSelf && !hole.Hidden.Contains(thing)) hole.Hidden.Add(thing); }

		// The same again for a wall model that another mod put back
		public static bool CutAgain(Room room, Hole hole, MeshFilter filter)
		{
			Source source = new Source(filter, new Material[0], hole.ToHatch * room.Root.worldToLocalMatrix * filter.transform.localToWorldMatrix);
			Mesh cut = Cut(source, hole.Area, null);
			if (cut != null) room.Swap(filter, cut);
			hole.Seen[filter] = filter.sharedMesh;
			return cut != null;
		}

		// Returns the model without what's in the box, or null if nothing is
		static Mesh Cut(Source source, Region box, Pile rest)
		{
			List<Point> added = new List<Point>();
			List<int>[] kept = new List<int>[source.Triangles.Length];
			bool any = false;
			for (int s = 0; s < kept.Length; ++s)
			{
				int[] triangles = source.Triangles[s];
				kept[s] = new List<int>(triangles.Length);
				for (int t = 0; t + 2 < triangles.Length; t += 3)
				{
					Point a = source.Points[triangles[t]], b = source.Points[triangles[t + 1]], c = source.Points[triangles[t + 2]];
					if (box.Misses(a.At, b.At, c.At))
					{
						kept[s].Add(triangles[t]);
						kept[s].Add(triangles[t + 1]);
						kept[s].Add(triangles[t + 2]);
						continue;
					}
					List<Point> inside = new List<Point> { a, b, c };
					List<List<Point>> outside = new List<List<Point>>();
					for (int side = 0; side < box.Limits.Count && inside.Count > 2; ++side)
					{
						List<Point> part = Split(inside, box, side, out inside);
						if (part.Count > 2) outside.Add(part);
					}
					if (inside.Count < 3)
					{
						kept[s].Add(triangles[t]);
						kept[s].Add(triangles[t + 1]);
						kept[s].Add(triangles[t + 2]);
						continue;
					}
					any = true;
					if (rest != null) rest.Add(source, source.MaterialOf(s), inside, Vector2.zero);
					foreach (List<Point> part in outside)
					{
						int first = source.Points.Length + added.Count;
						added.AddRange(part);
						for (int i = 2; i < part.Count; ++i) { kept[s].Add(first); kept[s].Add(first + i - 1); kept[s].Add(first + i); }
					}
				}
			}
			if (!any) return null;

			// back to the model's own space
			Mesh before = source.Shape, mesh = new Mesh { name = before.name };
			return Pile.Rewrite(mesh, before, source.Points, added, kept, source);
		}

		// Cuts a flat shape along one side of the box. Returns the part outside, and hands back the part inside.
		static List<Point> Split(List<Point> shape, Region box, int side, out List<Point> inside)
		{
			List<Point> outside = new List<Point>();
			inside = new List<Point>();
			for (int i = 0; i < shape.Count; ++i)
			{
				Point a = shape[i], b = shape[(i + 1) % shape.Count];
				float da = box.Outside(side, a.At), db = box.Outside(side, b.At); // more than 0 is outside
				if (da >= 0) outside.Add(a);
				if (da <= 0) inside.Add(a);
				if ((da > 0 && db < 0) || (da < 0 && db > 0))
				{
					Point cross = Point.Lerp(a, b, da / (da - db));
					outside.Add(cross);
					inside.Add(cross);
				}
			}
			return outside;
		}

		// Loose triangles, sorted by paint
		class Pile
		{
			readonly List<Point> points = new List<Point>();
			readonly Dictionary<Material, List<int>> triangles = new Dictionary<Material, List<int>>();
			bool hasUv2, hasTint;

			public bool IsEmpty { get { return points.Count == 0; } }

			public void AddInside(Source source, Region box, Vector2 move)
			{
				for (int s = 0; s < source.Triangles.Length; ++s)
				{
					int[] own = source.Triangles[s];
					for (int t = 0; t + 2 < own.Length; t += 3)
					{
						Point a = source.Points[own[t]], b = source.Points[own[t + 1]], c = source.Points[own[t + 2]];
						if (box.Misses(a.At, b.At, c.At)) continue;
						List<Point> inside = new List<Point> { a, b, c };
						for (int side = 0; side < box.Limits.Count && inside.Count > 2; ++side) Split(inside, box, side, out inside);
						if (inside.Count > 2) Add(source, source.MaterialOf(s), inside, move);
					}
				}
			}

			public void Add(Source source, Material material, List<Point> shape, Vector2 move)
			{
				if (material == null) return;
				hasUv2 |= source.HasUv2;
				hasTint |= source.HasTint;
				List<int> own;
				if (!triangles.TryGetValue(material, out own)) triangles.Add(material, own = new List<int>());
				int first = points.Count;
				foreach (Point point in shape)
				{
					Point moved = point;
					moved.At += (Vector3)move;
					points.Add(moved);
				}
				for (int i = 2; i < shape.Count; ++i)
				{
					own.Add(first);
					own.Add(source.IsMirrored ? first + i : first + i - 1);
					own.Add(source.IsMirrored ? first + i - 1 : first + i);
				}
			}

			public void Add(Material material, Vector2 uv, Vector3 normal, params Vector3[] shape)
			{
				List<int> own;
				if (!triangles.TryGetValue(material, out own)) triangles.Add(material, own = new List<int>());
				int first = points.Count;
				Vector3 along = Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.right;
				foreach (Vector3 at in shape) points.Add(new Point { At = at, Normal = normal, Uv = uv, Tangent = new Vector4(along.x, along.y, along.z, 1), Tint = Color.white });
				for (int i = 2; i < shape.Length; ++i) { own.Add(first); own.Add(first + i - 1); own.Add(first + i); }
			}

			public GameObject MakeObject(string name, Room room, Matrix4x4 toHatch)
			{
				GameObject made = new GameObject(name) { layer = Kerbals };
				made.transform.SetParent(room.Root, false);
				Matrix4x4 back = toHatch.inverse;
				made.transform.localPosition = back.MultiplyPoint3x4(Vector3.zero);
				made.transform.localRotation = Quaternion.LookRotation(back.MultiplyVector(Vector3.forward), back.MultiplyVector(Vector3.up));
				Mesh mesh = new Mesh { name = name };
				if (points.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
				Fill(mesh, points, hasUv2, hasTint, true);
				mesh.subMeshCount = triangles.Count;
				List<Material> materials = new List<Material>();
				foreach (KeyValuePair<Material, List<int>> pair in triangles) { mesh.SetTriangles(pair.Value, materials.Count); materials.Add(pair.Key); }
				mesh.RecalculateBounds();
				made.AddComponent<MeshFilter>().sharedMesh = mesh;
				made.AddComponent<MeshRenderer>().sharedMaterials = materials.ToArray();
				return made;
			}

			static void Fill(Mesh mesh, List<Point> points, bool hasUv2, bool hasTint, bool hasTangents)
			{
				mesh.SetVertices(points.ConvertAll(p => p.At));
				mesh.SetNormals(points.ConvertAll(p => p.Normal));
				if (hasTangents) mesh.SetTangents(points.ConvertAll(p => p.Tangent));
				mesh.SetUVs(0, points.ConvertAll(p => p.Uv));
				if (hasUv2) mesh.SetUVs(1, points.ConvertAll(p => p.Uv2));
				if (hasTint) mesh.SetColors(points.ConvertAll(p => p.Tint));
			}

			// The old model with other triangles and some points more
			public static Mesh Rewrite(Mesh mesh, Mesh before, Point[] old, List<Point> added, List<int>[] kept, Source source)
			{
				Matrix4x4 back = source.Matrix.inverse;
				List<Point> extra = added.ConvertAll(p =>
				{
					Vector3 along = back.MultiplyVector(p.Tangent).normalized;
					return new Point { At = back.MultiplyPoint3x4(p.At), Normal = back.MultiplyVector(p.Normal).normalized, Tangent = new Vector4(along.x, along.y, along.z, p.Tangent.w), Uv = p.Uv, Uv2 = p.Uv2, Tint = p.Tint };
				});
				if (old.Length + extra.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
				mesh.vertices = Join(before.vertices, extra.ConvertAll(p => p.At));
				if (before.normals.Length == old.Length) mesh.normals = Join(before.normals, extra.ConvertAll(p => p.Normal));
				if (source.HasTangents) mesh.tangents = Join(before.tangents, extra.ConvertAll(p => p.Tangent));
				if (before.uv.Length == old.Length) mesh.uv = Join(before.uv, extra.ConvertAll(p => p.Uv));
				if (source.HasUv2) mesh.uv2 = Join(before.uv2, extra.ConvertAll(p => p.Uv2));
				if (source.HasTint) mesh.colors = Join(before.colors, extra.ConvertAll(p => p.Tint));
				mesh.subMeshCount = kept.Length;
				for (int s = 0; s < kept.Length; ++s) mesh.SetTriangles(kept[s], s);
				mesh.RecalculateBounds();
				return mesh;
			}

			static T[] Join<T>(T[] one, List<T> two)
			{
				T[] all = new T[one.Length + two.Count];
				one.CopyTo(all, 0);
				two.CopyTo(all, one.Length);
				return all;
			}
		}
	}
}
