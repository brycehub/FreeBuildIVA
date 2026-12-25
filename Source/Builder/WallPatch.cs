using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Closes the hole a hatch leaves in the wall, using the wall around it
	public static class WallPatch
	{
		const int Kerbals = 16, Rays = 72;

		// An edge with wall on one side and nothing on the other
		class Edge
		{
			public Vector3 A, B, NormalA, NormalB; // seen along the way out: Z points outside
			public Vector2 UvA, UvB, AcrossX, AcrossY; // how the texture runs on this bit of wall
			public Material Material;
		}

		// A piece of the wall around the hole
		class Face
		{
			public Vector3 A, B, C;
			public Vector2 UvA, UvB, UvC;
			public Material Material;
		}

		// What the wall around the hole usually looks like
		class Look
		{
			public Material Material;
			public Vector2 Spot;
			public float Light;
		}

		class RimPoint
		{
			public float Angle;
			public Vector3 At, Normal;
			public Vector2 Uv, AcrossX, AcrossY;
			public Material Material;
			public float Reach; // how much further the wall steps back right next to here
		}

		public static GameObject Make(Room room, Room.HatchInfo hatch, Vector3 outward)
		{
			Transform root = room.Root;
			Vector3 center = root.InverseTransformPoint(hatch.Prop.position), up = Mathf.Abs(Vector3.Dot(outward, room.Up)) > 0.9f ? room.Front : room.Up;
			Matrix4x4 toHatch = Matrix4x4.TRS(center, Quaternion.LookRotation(outward, up), Vector3.one).inverse; // from the cabin's space
			Bounds size;
			if (!Measure(root, hatch, toHatch, out size)) return null;
			Vector2 middle = size.center;
			float reach = new Vector2(size.extents.x, size.extents.y).magnitude * 1.2f + 0.05f;

			GameObject patch = new GameObject("InteriorBuilder patch") { layer = Kerbals };
			patch.AddComponent<PieceTag>();
			patch.transform.SetParent(root, false);
			Matrix4x4 back = toHatch.inverse;
			patch.transform.localPosition = back.MultiplyPoint3x4(Vector3.zero);
			patch.transform.localRotation = Quaternion.LookRotation(outward, up);

			// nobody walks through it, hole or not
			GameObject block = new GameObject("InteriorBuilder patch block") { layer = Kerbals };
			block.transform.SetParent(patch.transform, false);
			BoxCollider box = block.AddComponent<BoxCollider>();
			box.size = new Vector3(size.size.x + 0.1f, size.size.y + 0.1f, 0.12f);
			box.center = new Vector3(middle.x, middle.y, 0.09f);

			List<Face> faces = new List<Face>();
			List<RimPoint> rim = FindRim(OpenEdges(room, toHatch, middle, reach, faces), middle, reach);
			if (rim == null) return patch; // the wall is whole, only the hatch was in front of it
			Fill(patch, rim, middle, faces);
			return patch;
		}

		// The hatch as seen along the way out, without the tunnel behind it
		public static bool Measure(Transform root, Room.HatchInfo hatch, Matrix4x4 toHatch, out Bounds size)
		{
			size = new Bounds();
			bool any = false;
			Transform tunnel = hatch.Hatch == null ? null : hatch.Hatch.tubeTransform;
			foreach (Renderer renderer in hatch.Prop.GetComponentsInChildren<Renderer>(true))
			{
				Mesh mesh = Item.MeshOf(renderer);
				if (mesh == null || (tunnel != null && renderer.transform.IsChildOf(tunnel))) continue;
				Matrix4x4 matrix = toHatch * root.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
				Bounds own = mesh.bounds;
				for (int i = 0; i < 8; ++i)
				{
					Vector3 corner = matrix.MultiplyPoint3x4(own.center + Vector3.Scale(own.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
					if (any) size.Encapsulate(corner); else { size = new Bounds(corner, Vector3.zero); any = true; }
				}
			}
			return any && size.size.x > 0.1f && size.size.y > 0.1f;
		}

		static List<Edge> OpenEdges(Room room, Matrix4x4 toHatch, Vector2 middle, float reach, List<Face> faces)
		{
			Dictionary<Vector3Int, int> spots = new Dictionary<Vector3Int, int>();
			Dictionary<long, Edge> open = new Dictionary<long, Edge>();
			HashSet<long> closed = new HashSet<long>();
			foreach (MeshRenderer renderer in room.WallRenderers())
			{
				Mesh mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
				Matrix4x4 matrix = toHatch * room.Root.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
				Bounds near = new Bounds(new Vector3(middle.x, middle.y, 0), new Vector3(reach * 4, reach * 4, 1.4f)), own = Transformed(mesh.bounds, matrix);
				if (!near.Intersects(own)) continue;

				Vector3[] points = mesh.vertices, normals = mesh.normals;
				Vector2[] uv = mesh.uv;
				for (int i = 0; i < points.Length; ++i) points[i] = matrix.MultiplyPoint3x4(points[i]);
				bool isMirrored = matrix.determinant < 0;
				for (int s = 0; s < mesh.subMeshCount; ++s)
				{
					int[] triangles = mesh.GetTriangles(s);
					Material material = renderer.sharedMaterials[Mathf.Min(s, renderer.sharedMaterials.Length - 1)];
					for (int t = 0; t + 2 < triangles.Length; t += 3)
					{
						Vector3 a = points[triangles[t]], b = points[triangles[t + 1]], c = points[triangles[t + 2]];
						if (!near.Contains(a) && !near.Contains(b) && !near.Contains(c)) continue;
						Vector3 facing = Vector3.Cross(b - a, c - a).normalized;
						if (isMirrored) facing = -facing;
						bool isWall = facing.z < -0.45f; // looks into the cabin
						Vector2 acrossX = Vector2.zero, acrossY = Vector2.zero;
						if (isWall && uv.Length == points.Length)
						{
							faces.Add(new Face { A = a, B = b, C = c, UvA = uv[triangles[t]], UvB = uv[triangles[t + 1]], UvC = uv[triangles[t + 2]], Material = material });
							Vector2 ab = (Vector2)b - (Vector2)a, ac = (Vector2)c - (Vector2)a, uvAb = uv[triangles[t + 1]] - uv[triangles[t]], uvAc = uv[triangles[t + 2]] - uv[triangles[t]];
							float det = ab.x * ac.y - ab.y * ac.x;
							if (Mathf.Abs(det) > 1e-8f)
							{
								acrossX = (uvAb * ac.y - uvAc * ab.y) / det;
								acrossY = (uvAc * ab.x - uvAb * ac.x) / det;
							}
						}
						for (int k = 0; k < 3; ++k)
						{
							int i = triangles[t + k], j = triangles[t + (k + 1) % 3];
							int first = Spot(spots, points[i]), second = Spot(spots, points[j]);
							if (first == second) continue;
							long key = first < second ? ((long)first << 32) | (uint)second : ((long)second << 32) | (uint)first;
							if (closed.Contains(key)) continue;
							if (open.ContainsKey(key)) { open.Remove(key); closed.Add(key); continue; }
							open.Add(key, !isWall ? null : new Edge
							{
								A = points[i], B = points[j], Material = material, AcrossX = acrossX, AcrossY = acrossY,
								NormalA = Turn(matrix, normals, i, facing), NormalB = Turn(matrix, normals, j, facing),
								UvA = i < uv.Length ? uv[i] : Vector2.zero, UvB = j < uv.Length ? uv[j] : Vector2.zero
							});
						}
					}
				}
			}
			List<Edge> edges = new List<Edge>();
			foreach (Edge edge in open.Values) if (edge != null && Mathf.Abs(edge.A.z) < 0.45f && Mathf.Abs(edge.B.z) < 0.45f) edges.Add(edge);
			return edges;
		}

		static Vector3 Turn(Matrix4x4 matrix, Vector3[] normals, int i, Vector3 otherwise) { return i < normals.Length ? matrix.MultiplyVector(normals[i]).normalized : otherwise; }

		public static Bounds Transformed(Bounds bounds, Matrix4x4 matrix)
		{
			Bounds result = new Bounds(matrix.MultiplyPoint3x4(bounds.center), Vector3.zero);
			for (int i = 0; i < 8; ++i) result.Encapsulate(matrix.MultiplyPoint3x4(bounds.center + Vector3.Scale(bounds.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
			return result;
		}

		static int Spot(Dictionary<Vector3Int, int> spots, Vector3 p)
		{
			Vector3Int key = new Vector3Int(Mathf.RoundToInt(p.x * 1000), Mathf.RoundToInt(p.y * 1000), Mathf.RoundToInt(p.z * 1000));
			int number;
			if (!spots.TryGetValue(key, out number)) spots.Add(key, number = spots.Count);
			return number;
		}

		// Looks outwards from the middle of the hatch until it meets the edge of the wall
		static List<RimPoint> FindRim(List<Edge> edges, Vector2 middle, float reach)
		{
			List<float> angles = new List<float>();
			for (int i = 0; i < Rays; ++i) angles.Add(i * 2 * Mathf.PI / Rays);
			foreach (Edge edge in edges)
			{
				// right into the corners
				foreach (Vector3 end in new[] { edge.A, edge.B })
				{
					Vector2 to = (Vector2)end - middle;
					if (to.magnitude < reach) angles.Add(Mathf.Repeat(Mathf.Atan2(to.y, to.x), 2 * Mathf.PI));
				}
			}
			angles.Sort();

			List<RimPoint> rim = new List<RimPoint>();
			int missed = 0;
			float last = -1;
			foreach (float angle in angles)
			{
				if (angle - last < 0.002f) continue;
				last = angle;
				Vector2 way = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
				RimPoint nearest = null;
				float distance = reach;
				foreach (Edge edge in edges)
				{
					Vector2 a = (Vector2)edge.A - middle, along = (Vector2)edge.B - (Vector2)edge.A;
					float cross = way.x * along.y - way.y * along.x;
					if (Mathf.Abs(cross) < 1e-7f) continue;
					float far = (a.x * along.y - a.y * along.x) / cross, on = (a.x * way.y - a.y * way.x) / cross;
					if (far < 0.08f || far >= distance || on < -0.004f || on > 1.004f) continue;
					on = Mathf.Clamp01(on);
					distance = far;
					nearest = new RimPoint { Angle = angle, At = Vector3.Lerp(edge.A, edge.B, on), Normal = Vector3.Lerp(edge.NormalA, edge.NormalB, on).normalized, Uv = Vector2.Lerp(edge.UvA, edge.UvB, on), AcrossX = edge.AcrossX, AcrossY = edge.AcrossY, Material = edge.Material };
				}
				if (nearest == null) ++missed; else rim.Add(nearest);
			}
			if (rim.Count < 12 || missed > (rim.Count + missed) * 0.25f) return null;

			// some walls have a second rim behind the first; where the first has a gap, don't jump to the other one
			List<RimPoint> steady = new List<RimPoint>();
			List<float> nearby = new List<float>();
			for (int i = 0; i < rim.Count; ++i)
			{
				nearby.Clear();
				for (int k = -7; k <= 7; ++k) nearby.Add(((Vector2)rim[(i + k + rim.Count) % rim.Count].At - middle).magnitude);
				nearby.Sort();
				float usual = nearby[7], own = ((Vector2)rim[i].At - middle).magnitude;
				if (Mathf.Abs(own - usual) < Mathf.Max(0.02f, usual * 0.07f) || IsCorner(rim, i, middle)) steady.Add(rim[i]);
			}
			if (steady.Count < 12) steady = rim;
			foreach (RimPoint point in steady)
			{
				float own = ((Vector2)point.At - middle).magnitude;
				foreach (RimPoint other in rim) // also the ones just left out: there the hole really is wider
				{
					float turn = Mathf.Abs(Mathf.DeltaAngle(point.Angle * Mathf.Rad2Deg, other.Angle * Mathf.Rad2Deg));
					if (turn < 22) point.Reach = Mathf.Max(point.Reach, Mathf.Min(0.12f, ((Vector2)other.At - middle).magnitude - own));
				}
			}
			return steady;
		}

		// In a square opening the corners really are further out: there the distance changes bit by bit, not in one jump
		static bool IsCorner(List<RimPoint> rim, int i, Vector2 middle)
		{
			Vector2 before = rim[(i - 1 + rim.Count) % rim.Count].At, at = rim[i].At, after = rim[(i + 1) % rim.Count].At;
			float jump = Mathf.Max(0.015f, (at - middle).magnitude * 0.2f);
			return (at - before).magnitude < jump && (at - after).magnitude < jump;
		}

		static void Fill(GameObject patch, List<RimPoint> rim, Vector2 middle, List<Face> faces)
		{
			// the look comes from whichever wall there's most of around the hole
			Dictionary<Material, int> counts = new Dictionary<Material, int>();
			Material material = null;
			foreach (RimPoint point in rim)
			{
				if (point.Material == null) continue;
				int count;
				counts.TryGetValue(point.Material, out count);
				counts[point.Material] = count + 1;
				if (material == null || counts[point.Material] > counts[material]) material = point.Material;
			}
			if (material == null) return;

			// Where the wall's pattern would run on under the hatch, carry on with it, from two opposite sides to the middle.
			// Otherwise use one clean spot of the wall for the whole patch: carrying on could bring back a painted door.
			Look around = LookAround(rim, middle, faces) ?? new Look { Material = material, Spot = rim[0].Uv };
			Surface upright = Strips(rim, material, middle, true), sideways = Strips(rim, material, middle, false);
			Surface best = upright == null || (sideways != null && sideways.Mismatch < upright.Mismatch) ? sideways : upright;
			LastMismatch = best == null ? 9 : best.Mismatch;
			LastLights = (best == null ? 0 : Light(material, best.Uv)).ToString("0.000") + " around " + around.Light.ToString("0.000") + " " + around.Material.name;
			// the black seal around a door shouldn't fill the whole hole
			if (best == null || best.Mismatch > 0.12f || Light(material, best.Uv) < around.Light * 0.5f)
			{
				best = Plain(rim, middle, around.Spot, faces);
				material = around.Material;
			}
			List<Vector3> points = best.Points, normals = best.Normals;
			List<Vector2> uv = best.Uv;
			List<int> triangles = best.Triangles;
			Mesh mesh = new Mesh { name = "InteriorBuilder patch" };
			mesh.SetVertices(points);
			mesh.SetNormals(normals);
			mesh.SetUVs(0, uv);
			mesh.SetTriangles(triangles, 0);
			mesh.RecalculateBounds();
			mesh.RecalculateTangents();
			patch.AddComponent<MeshFilter>().sharedMesh = mesh;
			patch.AddComponent<MeshRenderer>().sharedMaterial = material;
		}

		static Vector2 Along(RimPoint point, Vector2 way) { return point.AcrossX * way.x + point.AcrossY * way.y; }

		static float Difference(Color a, Color b) { return Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b); }

		public static float LastMismatch; // for testing
		public static string LastLights;

		class Surface
		{
			public readonly List<Vector3> Points = new List<Vector3>(), Normals = new List<Vector3>();
			public readonly List<Vector2> Uv = new List<Vector2>();
			public readonly List<int> Triangles = new List<int>();
			public float Mismatch; // how odd it looks, 0 is perfect

			public void Add(Vector3 point, Vector3 normal, Vector2 uv)
			{
				Points.Add(point);
				Normals.Add(normal);
				Uv.Add(uv);
			}
		}

		static Surface Plain(List<RimPoint> rim, Vector2 middle, Vector2 spot, List<Face> faces)
		{
			Vector3[] over = OverLip(rim, middle, faces);
			Surface surface = new Surface();
			Vector3 sum = Vector3.zero, facing = Vector3.zero;
			foreach (RimPoint point in rim) { sum += point.At; facing += point.Normal; }
			surface.Add(new Vector3(middle.x, middle.y, sum.z / rim.Count), facing.normalized, spot);
			for (int i = 0; i < rim.Count; ++i) surface.Add(over != null ? over[i] : rim[i].At + Past(rim[i], middle), over != null ? facing.normalized : rim[i].Normal, spot);
			if (over != null) surface.Points[0] = new Vector3(middle.x, middle.y, Mathf.Min(surface.Points[0].z, over[0].z));
			for (int i = 0; i < rim.Count; ++i)
			{
				surface.Triangles.Add(0);
				surface.Triangles.Add(1 + (i + 1) % rim.Count);
				surface.Triangles.Add(1 + i);
			}
			return surface;
		}

		// Some holes have a black lip all around. Then the patch goes over it, up to where the wall proper starts
		static Vector3[] OverLip(List<RimPoint> rim, Vector2 middle, List<Face> faces)
		{
			float[] widths = new float[rim.Count], depths = new float[rim.Count];
			List<float> found = new List<float>();
			for (int i = 0; i < rim.Count; ++i)
			{
				Vector2 away = ((Vector2)rim[i].At - middle).normalized;
				depths[i] = rim[i].At.z;
				bool isBlack = false;
				for (float far = 0.005f; far < 0.15f; far += 0.01f)
				{
					Vector2 uv;
					float depth;
					Face face = FaceAt(faces, (Vector2)rim[i].At + away * far, rim[i].At.z, out uv, out depth);
					bool isLip = face != null && Light(face.Material, new List<Vector2> { uv }) < 0.07f;
					if (!isLip)
					{
						if (isBlack) { widths[i] = far; found.Add(far); }
						break;
					}
					isBlack = true;
					depths[i] = Mathf.Min(depths[i], depth);
				}
			}
			LastLights += " lip " + found.Count + "/" + rim.Count;
			if (found.Count < rim.Count * 0.3f) return null;
			found.Sort();
			float usual = found[found.Count / 2], front = float.MaxValue;
			foreach (float depth in depths) front = Mathf.Min(front, depth);
			// clean outlines only: a true circle for a round hole
			List<float> sizes = rim.ConvertAll(point => ((Vector2)point.At - middle).magnitude);
			sizes.Sort();
			float round = sizes[sizes.Count / 2];
			bool isRound = sizes[sizes.Count / 10] > round * 0.88f && sizes[sizes.Count * 9 / 10] < round * 1.12f;
			Vector3[] over = new Vector3[rim.Count];
			// anything else becomes a straight-sided panel with its corners cut off, like the game's own hatches
			float left = 0, right = 0, bottom = 0, top = 0;
			foreach (RimPoint point in rim)
			{
				Vector2 at = (Vector2)point.At - middle;
				left = Mathf.Max(left, -at.x);
				right = Mathf.Max(right, at.x);
				bottom = Mathf.Max(bottom, -at.y);
				top = Mathf.Max(top, at.y);
			}
			for (int i = 0; i < over.Length; ++i)
			{
				Vector2 away = ((Vector2)rim[i].At - middle).normalized, at = middle + away * (round + usual + 0.01f);
				if (!isRound)
				{
					float x = Mathf.Abs(away.x) / ((away.x > 0 ? right : left) + usual + 0.01f), y = Mathf.Abs(away.y) / ((away.y > 0 ? top : bottom) + usual + 0.01f);
					at = middle + away / Mathf.Max(Mathf.Max(x, y), (x + y) / 1.8f);
				}
				over[i] = new Vector3(at.x, at.y, front - 0.004f);
			}
			return over;
		}

		// The patch reaches on behind the wall a little, so its edge never shows
		static Vector3 Past(RimPoint point, Vector2 middle)
		{
			Vector2 way = ((Vector2)point.At - middle).normalized;
			Vector3 along = new Vector3(way.x, way.y, 0), behind = -point.Normal;
			along = (along - behind * Vector3.Dot(along, behind)).normalized;
			return along * (0.035f + point.Reach) + behind * 0.006f;
		}

		// Where a line across the hole meets its rim on both sides
		static bool Across(List<RimPoint> rim, float at, bool upright, out RimPoint low, out RimPoint high)
		{
			low = high = null;
			int side = upright ? 0 : 1, along = 1 - side;
			for (int i = 0; i < rim.Count; ++i)
			{
				RimPoint a = rim[i], b = rim[(i + 1) % rim.Count];
				float from = a.At[side] - at, to = b.At[side] - at;
				if ((from > 0) == (to > 0)) continue;
				float f = from / (from - to);
				RimPoint nearer = f < 0.5f ? a : b;
				Vector3 place = Vector3.Lerp(a.At, b.At, f);
				RimPoint point = new RimPoint { At = place, Normal = Vector3.Lerp(a.Normal, b.Normal, f).normalized, AcrossX = nearer.AcrossX, AcrossY = nearer.AcrossY, Reach = Mathf.Max(a.Reach, b.Reach), Uv = nearer.Uv + Along(nearer, (Vector2)place - (Vector2)nearer.At) };
				if (low == null || place[along] < low.At[along]) low = point;
				if (high == null || place[along] > high.At[along]) high = point;
			}
			return low != null && high != null && low != high;
		}

		static Surface Strips(List<RimPoint> rim, Material material, Vector2 middle, bool upright)
		{
			foreach (RimPoint point in rim) if (point.Material != material) return null;
			int side = upright ? 0 : 1;
			List<float> lines = new List<float>();
			foreach (RimPoint point in rim) lines.Add(point.At[side]);
			lines.Sort();
			float first = lines[0], last = lines[lines.Count - 1];
			for (int i = 1; i < 24; ++i) lines.Add(Mathf.Lerp(first, last, i / 24f));
			lines.Sort();

			Surface surface = new Surface();
			List<Vector2> meetLow = new List<Vector2>(), meetHigh = new List<Vector2>(), inside = new List<Vector2>(), around = new List<Vector2>(), edge = new List<Vector2>(), outside = new List<Vector2>();
			RimPoint lowBefore = null, highBefore = null;
			float before = float.MinValue;
			foreach (float line in lines)
			{
				if (line - before < 0.004f && before > float.MinValue) continue;
				float at = Mathf.Clamp(line, first + 0.0005f, last - 0.0005f);
				RimPoint low, high;
				if (!Across(rim, at, upright, out low, out high)) continue;
				before = line;
				if (lowBefore != null)
				{
					Half(surface, lowBefore, low, highBefore, high, middle, upright);
					Half(surface, highBefore, high, lowBefore, low, middle, !upright);
				}
				lowBefore = low;
				highBefore = high;

				Vector2 half = ((Vector2)high.At - (Vector2)low.At) / 2;
				meetLow.Add(low.Uv + Along(low, half));
				meetHigh.Add(high.Uv + Along(high, -half));
				edge.Add(low.Uv);
				outside.Add(low.Uv - Along(low, half.normalized * 0.07f));
				edge.Add(high.Uv);
				outside.Add(high.Uv + Along(high, half.normalized * 0.07f));
				for (float f = 0.1f; f <= 1; f += 0.15f)
				{
					around.Add(low.Uv);
					inside.Add(low.Uv + Along(low, half * f));
					around.Add(high.Uv);
					inside.Add(high.Uv + Along(high, -half * f));
				}
			}
			if (surface.Points.Count == 0) return null;

			Color[] rimColors = Pictures.Sample(material, around), colors = Pictures.Sample(material, inside), one = Pictures.Sample(material, meetLow), two = Pictures.Sample(material, meetHigh);
			if (rimColors == null || colors == null) return null;
			// stripes and plain walls stay the same all the way in; doors and panels don't
			float drift = 0, apart = 0;
			for (int i = 0; i < colors.Length; ++i) drift += Difference(colors[i], rimColors[i]) / colors.Length;
			for (int i = 0; i < one.Length; ++i) apart += Difference(one[i], two[i]) / one.Length;
			surface.Mismatch = drift + apart * 0.5f;
			// a shadow painted around the door shouldn't fill the whole hole
			Color[] edges = Pictures.Sample(material, edge), beyond = Pictures.Sample(material, outside);
			float shade = 0;
			for (int i = 0; i < edges.Length; ++i) shade += Mathf.Max(0, beyond[i].grayscale - edges[i].grayscale) / edges.Length;
			if (shade > 0.08f) surface.Mismatch += 1;
			return surface;
		}

		// From one side of the hole to the middle, using the wall on that side
		static void Half(Surface surface, RimPoint a, RimPoint b, RimPoint oppositeA, RimPoint oppositeB, Vector2 middle, bool flip)
		{
			int first = surface.Points.Count;
			Vector3 middleA = (a.At + oppositeA.At) / 2, middleB = (b.At + oppositeB.At) / 2;
			Vector3 normalA = (a.Normal + oppositeA.Normal).normalized, normalB = (b.Normal + oppositeB.Normal).normalized;
			Vector3 startA = a.At + Past(a, middle), startB = b.At + Past(b, middle);
			surface.Add(startA, a.Normal, a.Uv + Along(a, (Vector2)startA - (Vector2)a.At));
			surface.Add(startB, b.Normal, a.Uv + Along(a, (Vector2)startB - (Vector2)a.At));
			surface.Add(middleB, normalB, a.Uv + Along(a, (Vector2)middleB - (Vector2)a.At));
			surface.Add(middleA, normalA, a.Uv + Along(a, (Vector2)middleA - (Vector2)a.At));
			int[] order = flip ? new[] { 0, 2, 1, 0, 3, 2 } : new[] { 0, 1, 2, 0, 2, 3 };
			// always facing into the cabin
			Vector3 facing = Vector3.Cross(surface.Points[first + order[1]] - surface.Points[first], surface.Points[first + order[2]] - surface.Points[first]);
			if (facing.z > 0) order = flip ? new[] { 0, 1, 2, 0, 2, 3 } : new[] { 0, 2, 1, 0, 3, 2 };
			foreach (int k in order) surface.Triangles.Add(first + k);
		}

		static float Light(Material material, List<Vector2> spots)
		{
			Color[] colors = Pictures.Sample(material, spots);
			if (colors == null || colors.Length == 0) return 1;
			float sum = 0;
			foreach (Color color in colors) sum += color.grayscale;
			return sum / colors.Length;
		}

		// The most ordinary colour of the wall just around the hole
		static Look LookAround(List<RimPoint> rim, Vector2 middle, List<Face> faces)
		{
			return LookAround(rim, middle, faces, new[] { 0.03f, 0.07f, 0.11f, 0.15f, 0.2f }, true)
				?? LookAround(rim, middle, faces, new[] { 0.25f, 0.3f, 0.36f, 0.43f, 0.5f }, true)
				?? LookAround(rim, middle, faces, new[] { 0.03f, 0.07f, 0.11f, 0.15f, 0.2f }, false);
		}

		// The most usual colour out of a lot of spots, rather not a shadow or a black edge
		public static Vector2 MostOrdinary(Material material, List<Vector2> spots)
		{
			Color[] colors = Pictures.Sample(material, spots);
			if (colors == null) return spots[spots.Count / 2];
			int best = 0;
			float least = float.MaxValue;
			for (int i = 0; i < spots.Count; ++i)
			{
				float difference = Mathf.Max(0, 0.25f - colors[i].grayscale) * spots.Count * 0.5f + Pictures.Unevenness(material, spots[i]) * spots.Count;
				for (int j = 0; j < spots.Count; ++j) difference += Mathf.Min(0.3f, Difference(colors[i], colors[j]));
				if (difference < least) { least = difference; best = i; }
			}
			return spots[best];
		}

		static Look LookAround(List<RimPoint> rim, Vector2 middle, List<Face> faces, float[] distances, bool notBlack)
		{
			Dictionary<Material, List<Vector2>> spots = new Dictionary<Material, List<Vector2>>();
			Material most = null;
			int step = Mathf.Max(1, rim.Count / 60);
			for (int i = 0; i < rim.Count; i += step)
			{
				Vector2 away = ((Vector2)rim[i].At - middle).normalized;
				foreach (float far in distances)
				{
					Vector2 uv;
					Face face = FaceAt(faces, (Vector2)rim[i].At + away * far, rim[i].At.z, out uv);
					if (face == null || face.Material == null) continue;
					List<Vector2> own;
					if (!spots.TryGetValue(face.Material, out own)) spots.Add(face.Material, own = new List<Vector2>());
					own.Add(uv);
					if (most == null || own.Count > spots[most].Count) most = face.Material;
				}
			}
			if (most == null) return null;
			List<Vector2> all = spots[most];
			Color[] colors = Pictures.Sample(most, all);
			if (colors == null) return new Look { Material = most, Spot = all[all.Count / 2] };
			if (notBlack)
			{
				// the paint around a door can be black all over: that would look like a hole
				List<int> lit = new List<int>();
				for (int i = 0; i < colors.Length; ++i) if (colors[i].grayscale > 0.07f) lit.Add(i);
				if (lit.Count < 8 || lit.Count < colors.Length * 0.06f) return null;
				List<Vector2> before = all;
				Color[] beforeColors = colors;
				all = lit.ConvertAll(i => before[i]);
				colors = lit.ConvertAll(i => beforeColors[i]).ToArray();
			}
			int best = 0;
			float least = float.MaxValue;
			for (int i = 0; i < all.Count; ++i)
			{
				// rather the wall than the shadow painted around a door
				float difference = Mathf.Max(0, 0.25f - colors[i].grayscale) * all.Count * 0.5f + Pictures.Unevenness(most, all[i]) * all.Count;
				for (int j = 0; j < all.Count; ++j) difference += Mathf.Min(0.3f, Difference(colors[i], colors[j]));
				if (difference < least) { least = difference; best = i; }
			}
			return new Look { Material = most, Spot = all[best], Light = colors[best].grayscale };
		}

		// The bit of wall at a place, the one closest in depth if there are several
		static Face FaceAt(List<Face> faces, Vector2 at, float depth, out Vector2 uv)
		{
			float found;
			return FaceAt(faces, at, depth, out uv, out found);
		}

		static Face FaceAt(List<Face> faces, Vector2 at, float depth, out Vector2 uv, out float itsDepth)
		{
			Face found = null;
			float least = 0.15f;
			uv = Vector2.zero;
			itsDepth = depth;
			foreach (Face face in faces)
			{
				Vector2 ab = (Vector2)face.B - (Vector2)face.A, ac = (Vector2)face.C - (Vector2)face.A, ap = at - (Vector2)face.A;
				float det = ab.x * ac.y - ab.y * ac.x;
				if (Mathf.Abs(det) < 1e-9f) continue;
				float v = (ap.x * ac.y - ap.y * ac.x) / det, w = (ab.x * ap.y - ab.y * ap.x) / det;
				if (v < 0 || w < 0 || v + w > 1) continue;
				float here = face.A.z + (face.B.z - face.A.z) * v + (face.C.z - face.A.z) * w, away = Mathf.Abs(here - depth);
				if (away >= least) continue;
				least = away;
				itsDepth = here;
				found = face;
				uv = face.UvA + (face.UvB - face.UvA) * v + (face.UvC - face.UvA) * w;
			}
			return found;
		}
	}

	// Reads colours out of textures that only live on the graphics card
	public static class Pictures
	{
		const int Size = 256;
		static readonly Dictionary<Texture, Color[]> known = new Dictionary<Texture, Color[]>();

		// How much the picture changes right around a spot
		public static float Unevenness(Material material, Vector2 spot)
		{
			List<Vector2> spots = new List<Vector2> { spot };
			for (int x = -1; x <= 1; ++x) for (int y = -1; y <= 1; ++y) spots.Add(spot + new Vector2(x, y) * (1.5f / Size));
			Color[] colors = Sample(material, spots);
			float most = 0;
			foreach (Color color in colors) most = Mathf.Max(most, Mathf.Abs(color.grayscale - colors[0].grayscale));
			return most;
		}

		public static Color[] Sample(Material material, List<Vector2> spots)
		{
			Texture texture = material.HasProperty("_MainTex") ? material.mainTexture : null;
			if (texture == null) return null;
			Color[] picture;
			if (!known.TryGetValue(texture, out picture))
			{
				RenderTexture before = RenderTexture.active, small = RenderTexture.GetTemporary(Size, Size, 0, RenderTextureFormat.ARGB32);
				try
				{
					Graphics.Blit(texture, small);
					RenderTexture.active = small;
					Texture2D copy = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
					copy.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
					picture = copy.GetPixels();
					Object.Destroy(copy);
				}
				finally
				{
					RenderTexture.active = before;
					RenderTexture.ReleaseTemporary(small);
				}
				known.Add(texture, picture);
			}
			Color[] colors = new Color[spots.Count];
			for (int i = 0; i < colors.Length; ++i)
			{
				Vector2 uv = Vector2.Scale(spots[i], material.mainTextureScale) + material.mainTextureOffset;
				int x = Mathf.Clamp((int)(Mathf.Repeat(uv.x, 1) * Size), 0, Size - 1), y = Mathf.Clamp((int)(Mathf.Repeat(uv.y, 1) * Size), 0, Size - 1);
				colors[i] = picture[y * Size + x];
			}
			return colors;
		}
	}
}
