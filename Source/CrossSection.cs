// Joining two cabins without a doorway. Each cabin is sliced just inside its end wall, which gives the exact outline of
// its floor, walls, ceiling and anything standing against the wall. The opening is the space both outlines share, and
// the lining carries those same surfaces straight across the joint.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA
{
	// A straight piece of a cabin's outline
	class Segment
	{
		public int Side; // 0 or 1
		public float X0, Y0, X1, Y1;
		public float FaceX, FaceY; // the direction that's open space
		public int Look = -1; // which mesh it came from, or -1 if that has nothing worth copying
		public Vector2 UV0, UV1; // texture position at each end
		public Vector2 Light0, Light1; // the same in the second layer, where some cabins have their lighting painted on
		public bool HasLight;
		public Vector2 UVInwards; // how that changes per metre going into the cabin
		public float Reach; // how far into the cabin that holds
		public bool Repeats; // whether there's enough of it to repeat. If not, it gets stretched.
		public float Back; // how far behind the slice the texture restarts. Everything after that point is a mirror image.
		public float Onwards; // how far the real surface goes on past the slice, with the same pattern
		public Vector3 Normal0, Normal1;

		// How much shorter it is straight across than level, as the strips see it
		public float Across { get { float dx = TX1 - TX0, dy = TY1 - TY0, length = (float)Math.Sqrt(dx * dx + dy * dy); return length < 1e-7f ? 1 : dy / length; } }

		// the same line, turned (see Opening), with the lower end first
		public float TX0, TY0, TX1, TY1;
		public bool OpenOnRight;

		// Texture position at a place along the line, some distance on from where the texture restarts.
		// Runs into the cabin's own pattern and back again, as often as it takes.
		public Vector2 TextureAt(float along, float distance)
		{
			float into = distance;
			if (Reach < 0.01f) into = 0;
			else
			{
				into %= 2 * Reach;
				if (into > Reach) into = 2 * Reach - into;
			}
			return UV0 + (UV1 - UV0) * along + UVInwards * into;
		}

		public float XAt(float y)
		{
			float height = TY1 - TY0;
			return height < 1e-7f ? TX0 : TX0 + (TX1 - TX0) * (y - TY0) / height;
		}

		// Texture position for a panel that starts here and is "length" long, part of the way along it. Past the slice there may
		// still be some of the real pattern, and that gets stretched over all of it. If not, it's the cabin's own pattern again.
		public Vector2 PanelAt(float along, float share, float length)
		{
			if (Onwards > 0.02f) return UV0 + (UV1 - UV0) * along - UVInwards * (Math.Min(Onwards, length) * share);
			return TextureAt(along, Back + share * (Repeats ? length : Math.Min(length, Reach * 0.999f)));
		}

		public Vector2 LightAt(float along) { return Light0 + (Light1 - Light0) * along; }

		public float DistanceTo(float x, float y) { return Distance(x, y, X0, Y0, X1, Y1); }

		public static float Distance(float x, float y, float x0, float y0, float x1, float y1)
		{
			float dx = x1 - x0, dy = y1 - y0, length = dx * dx + dy * dy;
			float t = length < 1e-12f ? 0 : Math.Max(0, Math.Min(1, ((x - x0) * dx + (y - y0) * dy) / length));
			float ox = x0 + dx * t - x, oy = y0 + dy * t - y;
			return (float)Math.Sqrt(ox * ox + oy * oy);
		}
	}

	static class Slicer
	{
		// Adds the outline of a mesh where it crosses the slice
		public static void Add(List<Segment> result, int side, float outward, float depth, int look, Vector3[] points, int[] triangles, Vector2[] uv, Vector3[] normals, Vector2[] light = null)
		{
			bool hasUV = uv != null && uv.Length == points.Length, hasNormals = normals != null && normals.Length == points.Length;
			for (int t = 0; t + 2 < triangles.Length; t += 3)
			{
				int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
				float da = points[a].z * outward - depth, db = points[b].z * outward - depth, dc = points[c].z * outward - depth;
				bool pa = da > 0, pb = db > 0, pc = dc > 0;
				if (pa == pb && pb == pc) continue;

				// rotate so that a is on its own side of the slice
				if (pa == pc) { int i = a; a = b; b = c; c = i; float d = da; da = db; db = dc; dc = d; }
				else if (pa == pb) { int i = c; c = b; b = a; a = i; float d = dc; dc = db; db = da; da = d; }

				Vector3 ab = points[b] - points[a], ac = points[c] - points[a], normal = Vector3.Cross(ab, ac);
				float size = normal.magnitude, across = (float)Math.Sqrt(normal.x * normal.x + normal.y * normal.y);
				if (size < 1e-10f || across < size * 0.02f) continue; // lies flat against the slice

				float u = da / (da - db), v = da / (da - dc);
				Vector3 p = points[a] + ab * u, q = points[a] + ac * v;
				Segment segment = new Segment
				{
					Side = side, Look = look,
					X0 = Round(p.x), Y0 = Round(p.y), X1 = Round(q.x), Y1 = Round(q.y),
					FaceX = normal.x / across, FaceY = normal.y / across
				};
				if (segment.X0 == segment.X1 && segment.Y0 == segment.Y1) continue;

				Vector3 facing = new Vector3(segment.FaceX, segment.FaceY, 0);
				segment.Normal0 = hasNormals ? Blend(normals[a], normals[b], u, facing) : facing;
				segment.Normal1 = hasNormals ? Blend(normals[a], normals[c], v, facing) : facing;
				if (light != null && light.Length == points.Length)
				{
					segment.HasLight = true;
					segment.Light0 = light[a] + (light[b] - light[a]) * u;
					segment.Light1 = light[a] + (light[c] - light[a]) * v;
				}
				if (hasUV)
				{
					segment.UV0 = uv[a] + (uv[b] - uv[a]) * u;
					segment.UV1 = uv[a] + (uv[c] - uv[a]) * v;

					// follow the surface into the cabin and see how the texture moves
					Vector3 unit = normal * (1 / size), axis = new Vector3(0, 0, outward);
					Vector3 along = axis - unit * Vector3.Dot(axis, unit);
					Vector3 inwards = along * (-1 / along.sqrMagnitude);
					float bb = ab.sqrMagnitude, bc = Vector3.Dot(ab, ac), cc = ac.sqrMagnitude, ib = Vector3.Dot(inwards, ab), ic = Vector3.Dot(inwards, ac);
					float determinant = bb * cc - bc * bc;
					if (Math.Abs(determinant) > 1e-14f)
					{
						float wb = (cc * ib - bc * ic) / determinant, wc = (bb * ic - bc * ib) / determinant;
						segment.UVInwards = (uv[b] - uv[a]) * wb + (uv[c] - uv[a]) * wc;
						segment.Reach = -Math.Min(da, Math.Min(db, dc));
					}
				}
				result.Add(segment);
			}
		}

		// Close enough to be the same point, so that neighbouring pieces meet exactly
		static float Round(float v) { return (float)Math.Round(v * 1000) / 1000; }

		static Vector3 Blend(Vector3 a, Vector3 b, float t, Vector3 fallback)
		{
			Vector3 n = a + (b - a) * t;
			n.z = 0;
			return n.sqrMagnitude < 0.01f || Vector3.Dot(n, fallback) < 0 ? fallback : n.normalized;
		}

		// The plain shape around a set of points, anticlockwise
		public static List<Vector2> Hull(List<Vector2> corners)
		{
			corners.Sort((p, q) => p.x != q.x ? p.x.CompareTo(q.x) : p.y.CompareTo(q.y));
			List<Vector2> hull = new List<Vector2>();
			for (int pass = 0; pass < 2; ++pass)
			{
				int start = hull.Count;
				foreach (Vector2 p in corners)
				{
					while (hull.Count >= start + 2 && Turn(hull[hull.Count - 2], hull[hull.Count - 1], p) <= 1e-5f) hull.RemoveAt(hull.Count - 1);
					hull.Add(p);
				}
				if (hull.Count > 0) hull.RemoveAt(hull.Count - 1);
				corners.Reverse();
			}
			return hull;
		}

		// Takes out boxes, bins and so on that stand clear of the walls, so they don't get stretched across the joint.
		// They're cut off at the slice, so each needs a plain back.
		public static List<Back> TakeFurniture(List<Segment> outline)
		{
			List<Back> backs = new List<Back>();
			int[] group = Chains(outline);
			Dictionary<int, List<Segment>> chains = new Dictionary<int, List<Segment>>();
			double total = 0;
			for (int i = 0; i < group.Length; ++i)
			{
				List<Segment> chain;
				if (!chains.TryGetValue(Root(group, i), out chain)) chains.Add(Root(group, i), chain = new List<Segment>());
				chain.Add(outline[i]);
				total += ViewFrom(outline[i], 0, 0);
			}
			HashSet<Segment> taken = new HashSet<Segment>();
			foreach (List<Segment> chain in chains.Values)
			{
				double view = 0;
				float cx = 0, cy = 0, size = 0;
				foreach (Segment s in chain)
				{
					float length = Distance(s);
					view += ViewFrom(s, 0, 0);
					cx += (s.X0 + s.X1) * 0.5f * length;
					cy += (s.Y0 + s.Y1) * 0.5f * length;
					size += length;
				}
				cx /= size; cy /= size;
				float outwards = 0, reach = 0;
				foreach (Segment s in chain)
				{
					float x = (s.X0 + s.X1) * 0.5f - cx, y = (s.Y0 + s.Y1) * 0.5f - cy, length = Distance(s);
					outwards += (s.FaceX * x + s.FaceY * y) * length;
					reach += (float)Math.Sqrt(x * x + y * y) * length;
				}
				// furniture faces away from its own middle, and the cabin still has to be closed without it
				if (outwards < reach * 0.3f || Math.Abs(view) > 0.7 * Math.PI || total - view < 1.4 * Math.PI) continue;
				total -= view;
				List<Vector2> corners = new List<Vector2>();
				foreach (Segment s in chain)
				{
					taken.Add(s);
					corners.Add(new Vector2(s.X0, s.Y0));
					corners.Add(new Vector2(s.X1, s.Y1));
				}
				List<Vector2> hull = Hull(corners);
				if (hull.Count >= 3) backs.Add(new Back { Shape = hull, Look = chain[0].Look, UV = chain[0].UV0, Light = chain[0].Light0 });
			}
			outline.RemoveAll(taken.Contains);
			return backs;
		}

		static float Distance(Segment s) { return Segment.Distance(s.X0, s.Y0, s.X1, s.Y1, s.X1, s.Y1); }

		static float Turn(Vector2 a, Vector2 b, Vector2 c) { return (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x); }

		// Whether a mesh has a back as well as a front: every edge is shared by two triangles
		public static bool IsClosed(Vector3[] points, int[][] triangles)
		{
			Dictionary<Vector3, int> places = new Dictionary<Vector3, int>();
			int[] place = new int[points.Length];
			for (int i = 0; i < points.Length; ++i)
			{
				Vector3 key = new Vector3((float)Math.Round(points[i].x * 1000), (float)Math.Round(points[i].y * 1000), (float)Math.Round(points[i].z * 1000));
				if (!places.TryGetValue(key, out place[i])) { place[i] = places.Count; places.Add(key, place[i]); }
			}
			Dictionary<long, int> edges = new Dictionary<long, int>();
			foreach (int[] part in triangles)
			{
				for (int t = 0; t + 2 < part.Length; t += 3)
				{
					for (int e = 0; e < 3; ++e)
					{
						int a = place[part[t + e]], b = place[part[t + (e + 1) % 3]];
						if (a == b) continue;
						long key = ((long)Math.Min(a, b) << 32) | (uint)Math.Max(a, b);
						int balance;
						edges.TryGetValue(key, out balance);
						edges[key] = balance + (a < b ? 1 : -1);
					}
				}
			}
			int open = 0;
			foreach (int balance in edges.Values) if (balance != 0) ++open;
			return open <= edges.Count * 0.02f;
		}

		// Some interiors have an outer skin too, facing away from the cabin. Seen from the hatch, which is always in open
		// space, furniture shows its front and comes out even. Only a skin shows more back than front.
		public static void DropOuterSkins(List<Segment> outline)
		{
			int[] group = Chains(outline);
			Dictionary<int, double> around = new Dictionary<int, double>();
			for (int i = 0; i < group.Length; ++i)
			{
				double sum;
				around.TryGetValue(Root(group, i), out sum);
				around[Root(group, i)] = sum + ViewFrom(outline[i], 0, 0);
			}
			int kept = 0;
			for (int i = 0; i < group.Length; ++i)
			{
				if (around[Root(group, i)] > -0.3 * Math.PI) outline[kept++] = outline[i];
			}
			outline.RemoveRange(kept, outline.Count - kept);
		}

		// Groups lines that are connected end to end
		static int[] Chains(List<Segment> outline)
		{
			Dictionary<Vector2, int> corners = new Dictionary<Vector2, int>();
			int[] group = new int[outline.Count];
			for (int i = 0; i < group.Length; ++i)
			{
				group[i] = i;
				foreach (Vector2 corner in new[] { new Vector2(outline[i].X0, outline[i].Y0), new Vector2(outline[i].X1, outline[i].Y1) })
				{
					int other;
					if (corners.TryGetValue(corner, out other)) group[Root(group, i)] = Root(group, other);
					else corners.Add(corner, i);
				}
			}
			return group;
		}

		public static int Root(int[] group, int i)
		{
			while (group[i] != i) i = group[i] = group[group[i]];
			return i;
		}

		// Joins loose ends that are close together, so that a crack in the model can't cut a room in two
		public static List<Segment> CloseCracks(List<Segment> outline)
		{
			const float Widest = 0.15f;
			Dictionary<Vector2, List<Segment>> corners = new Dictionary<Vector2, List<Segment>>();
			foreach (Segment s in outline)
			{
				foreach (Vector2 end in new[] { new Vector2(s.X0, s.Y0), new Vector2(s.X1, s.Y1) })
				{
					List<Segment> there;
					if (!corners.TryGetValue(end, out there)) corners.Add(end, there = new List<Segment>());
					there.Add(s);
				}
			}
			List<Vector2> loose = new List<Vector2>();
			foreach (KeyValuePair<Vector2, List<Segment>> corner in corners) if (corner.Value.Count == 1) loose.Add(corner.Key);
			List<Segment> result = new List<Segment>(outline);
			while (loose.Count > 1)
			{
				int one = -1, two = -1;
				float nearest = Widest;
				for (int i = 0; i < loose.Count; ++i)
				{
					for (int k = i + 1; k < loose.Count; ++k)
					{
						float distance = (loose[i] - loose[k]).magnitude;
						if (distance >= nearest || corners[loose[i]][0] == corners[loose[k]][0]) continue;
						nearest = distance;
						one = i;
						two = k;
					}
				}
				if (one < 0) break;
				Vector2 a = loose[one], b = loose[two], along = (b - a) * (1 / Math.Max(1e-6f, nearest));
				Segment first = corners[a][0], second = corners[b][0];
				float x = first.FaceX + second.FaceX, y = first.FaceY + second.FaceY, facing = -along.y * x + along.x * y < 0 ? -1 : 1;
				result.Add(new Segment { Side = first.Side, X0 = a.x, Y0 = a.y, X1 = b.x, Y1 = b.y, FaceX = -along.y * facing, FaceY = along.x * facing, Look = -1 });
				loose.RemoveAt(two);
				loose.RemoveAt(one);
			}
			return result;
		}

		// Whether there's a surface facing the hatch whichever way you look from it
		public static bool IsClosedAround(List<Segment> outline)
		{
			const int Ways = 90, Missing = 1; // a hairline crack is fine
			int missed = 0;
			for (int i = 0; i < Ways; ++i)
			{
				double angle = (i + 0.37) * 2 * Math.PI / Ways;
				float wx = (float)Math.Cos(angle), wy = (float)Math.Sin(angle);
				bool hit = false;
				foreach (Segment s in outline)
				{
					if (s.FaceX * wx + s.FaceY * wy > 0) continue;
					float dx = s.X1 - s.X0, dy = s.Y1 - s.Y0, cross = wx * dy - wy * dx;
					if (Math.Abs(cross) < 1e-9f) continue;
					float distance = (s.X0 * dy - s.Y0 * dx) / cross, on = (s.X0 * wy - s.Y0 * wx) / cross;
					if (distance > 0 && on > -0.002f && on < 1.002f) { hit = true; break; }
				}
				if (!hit && ++missed > Missing) return false;
			}
			return true;
		}

		// How much of the view from a point this fills, in radians. Negative if it faces away.
		public static double ViewFrom(Segment s, double x, double y)
		{
			double ax = s.X0 - x, ay = s.Y0 - y, bx = s.X1 - x, by = s.Y1 - y;
			double angle = Math.Abs(Math.Atan2(ax * by - ay * bx, ax * bx + ay * by));
			return (ax + bx) * s.FaceX + (ay + by) * s.FaceY < 0 ? angle : -angle;
		}

		// Two copies of the same cabin never line up to the last decimal. Pull together anything that's nearly touching.
		public static void Snap(List<Segment> moving, List<Segment> still)
		{
			foreach (Segment segment in moving)
			{
				Snap(ref segment.X0, ref segment.Y0, still);
				Snap(ref segment.X1, ref segment.Y1, still);
			}
			moving.RemoveAll(s => s.X0 == s.X1 && s.Y0 == s.Y1 || IsStub(s));
		}

		// A short bit can end up lying across the way it faces when only one of its ends gets pulled over
		static bool IsStub(Segment s)
		{
			const float Short = 0.025f;
			float dx = s.X1 - s.X0, dy = s.Y1 - s.Y0, length = (float)Math.Sqrt(dx * dx + dy * dy);
			return length < Short && Math.Abs(dx * s.FaceX + dy * s.FaceY) > length * 0.5f;
		}

		static void Snap(ref float x, ref float y, List<Segment> still)
		{
			const float Near = 0.012f;
			float best = Near * Near, bestX = x, bestY = y, bestLine = Near, lineX = x, lineY = y;
			foreach (Segment s in still)
			{
				if (Math.Min(s.X0, s.X1) > x + Near || Math.Max(s.X0, s.X1) < x - Near || Math.Min(s.Y0, s.Y1) > y + Near || Math.Max(s.Y0, s.Y1) < y - Near) continue;
				Corner(s.X0, s.Y0, x, y, ref best, ref bestX, ref bestY);
				Corner(s.X1, s.Y1, x, y, ref best, ref bestX, ref bestY);
				float distance = s.DistanceTo(x, y);
				if (distance >= bestLine) continue;
				bestLine = distance;
				float dx = s.X1 - s.X0, dy = s.Y1 - s.Y0, t = Math.Max(0, Math.Min(1, ((x - s.X0) * dx + (y - s.Y0) * dy) / (dx * dx + dy * dy)));
				lineX = s.X0 + dx * t;
				lineY = s.Y0 + dy * t;
			}
			if (best < Near * Near) { x = bestX; y = bestY; }
			else if (bestLine < Near) { x = lineX; y = lineY; }
		}

		static void Corner(float cx, float cy, float x, float y, ref float best, ref float bestX, ref float bestY)
		{
			float d = (cx - x) * (cx - x) + (cy - y) * (cy - y);
			if (d < best) { best = d; bestX = cx; bestY = cy; }
		}
	}

	// A flat back for something that was only modelled from the front, or got cut off
	class Back
	{
		public List<Vector2> Shape;
		public int Look;
		public Vector2 UV, Light; // one spot of the texture, used all over
		public float Depth;
	}

	// The space two cabins share. The outlines are cut into thin level strips, and each strip into the gaps between
	// lines, so every edge of the opening is a real edge of one of the cabins.
	class Opening
	{
		public struct Edge
		{
			public float X0, Y0, X1, Y1, FaceX, FaceY;
			public Segment A, B; // the surface each cabin has here, if any
			public bool SolidA, SolidB; // which cabins end here. If only one does, the other keeps its wall beyond this edge.
			public bool IsSpeck; // tiny, so it's lit like the surface next to it
			public float LitX, LitY;
		}

		class Gap
		{
			public float Y0, Y1, L0, L1, R0, R1; // left and right ends at the bottom and top
			public Segment Left, Right;
			public Segment[] NearLeft = new Segment[2], NearRight = new Segment[2];
			public Gap Previous, Next;
			public bool[] Open = new bool[2];
			public bool[] InCabin = new bool[2];
			public bool InOpening, Seen;
			public float CoveredBelow, CoveredAbove;
			public readonly List<Gap> Below = new List<Gap>(), Above = new List<Gap>();
			public float Area { get { return (Y1 - Y0) * (R0 - L0 + R1 - L1) * 0.5f; } }
		}

		// Working at an odd angle means floors and ceilings are never exactly level with a strip
		static readonly float cos = (float)Math.Cos(0.2741), sin = (float)Math.Sin(0.2741);

		readonly List<List<Gap>> strips = new List<List<Gap>>();
		readonly List<float> stripTops = new List<float>();
		readonly float[] distance = new float[Grid.Size * Grid.Size];
		readonly List<int>[] nearby = new List<int>[Grid.Size * Grid.Size];
		float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;

		public readonly List<Edge> Edges = new List<Edge>();
		public float Area { get; private set; }
		public float AreaA { get; private set; }
		public float AreaB { get; private set; }

		public static Opening Find(List<Segment> a, List<Segment> b, bool isChamberA = false, bool isChamberB = false)
		{
			List<Segment> all = new List<Segment>(a);
			all.AddRange(b);
			if (a.Count == 0 || b.Count == 0) return null;
			const int Most = 2400;
			if (all.Count > Most)
			{
				all.Sort((p, q) => Length(q).CompareTo(Length(p)));
				all.RemoveRange(Most, all.Count - Most);
			}

			Opening opening = new Opening();
			opening.MakeStrips(all);
			opening.LinkStrips();
			opening.FindOpenSpace(all);
			Gap start = opening.NearestToCenter();
			if (start == null) return null;

			opening.AreaA = opening.Spread(start, g => g.Open[0], g => g.InCabin[0] = true);
			opening.AreaB = opening.Spread(start, g => g.Open[1], g => g.InCabin[1] = true);
			opening.StayInCompartments(start);
			// the rest of that cabin isn't part of the way through, so to the other side it's as good as solid
			opening.IsCompartment |= isChamberA || isChamberB;
			if (opening.IsCompartment) foreach (Gap gap in opening.All()) for (int side = 0; side < 2; ++side) gap.Open[side] &= gap.InCabin[side];
			opening.FillPosts();
			opening.Area = opening.Spread(start, g => g.Open[0] && g.Open[1], g => g.InOpening = true);
			opening.FindEdges();
			opening.MeasureDistances();
			opening.Backs = new[] { opening.FindBacks(0), opening.FindBacks(1) };
			return opening;
		}

		// The shape of just one cabin's compartment
		public static Opening FindAlone(List<Segment> outline, int side, bool isPatched = false)
		{
			if (isPatched) outline = Slicer.CloseCracks(outline);
			List<Segment> twin = new List<Segment>();
			foreach (Segment s in outline) twin.Add(new Segment { Side = 1 - side, X0 = s.X0, Y0 = s.Y0, X1 = s.X1, Y1 = s.Y1, FaceX = s.FaceX, FaceY = s.FaceY, Look = -1 });
			return side == 0 ? Find(outline, twin, true, true) : Find(twin, outline, true, true);
		}

		// 1 for a shape without any notches or bits sticking in
		public float Plainness
		{
			get
			{
				List<Vector2> corners = new List<Vector2>();
				foreach (Edge edge in Edges) { corners.Add(new Vector2(edge.X0, edge.Y0)); corners.Add(new Vector2(edge.X1, edge.Y1)); }
				if (corners.Count < 3) return 0;
				List<Vector2> hull = Slicer.Hull(corners);
				float area = 0;
				for (int i = 0; i < hull.Count; ++i) { Vector2 p = hull[i], q = hull[(i + 1) % hull.Count]; area += p.x * q.y - q.x * p.y; }
				return Area / Math.Max(1e-4f, Math.Abs(area) * 0.5f);
			}
		}

		// Whether two shapes are the same, give or take a centimetre
		public bool IsLike(Opening other)
		{
			const float Close = 0.012f;
			if (Math.Abs(Area - other.Area) > other.Area * 0.02f) return false;
			foreach (Edge edge in Edges) if (Math.Abs(other.DistanceAt((edge.X0 + edge.X1) * 0.5f, (edge.Y0 + edge.Y1) * 0.5f)) > Close) return false;
			return true;
		}

		// The cabin's own surfaces next to a hole that a hatch used to fill
		public List<Segment>[] Rims { get; private set; }

		static float Length(Segment s) { return (s.X1 - s.X0) * (s.X1 - s.X0) + (s.Y1 - s.Y0) * (s.Y1 - s.Y0); }

		void MakeStrips(List<Segment> all)
		{
			List<float> levels = new List<float>();
			foreach (Segment s in all)
			{
				s.TX0 = s.X0 * cos - s.Y0 * sin; s.TY0 = s.X0 * sin + s.Y0 * cos;
				s.TX1 = s.X1 * cos - s.Y1 * sin; s.TY1 = s.X1 * sin + s.Y1 * cos;
				if (s.TY0 > s.TY1)
				{
					float t = s.TX0; s.TX0 = s.TX1; s.TX1 = t;
					t = s.TY0; s.TY0 = s.TY1; s.TY1 = t;
				}
				s.OpenOnRight = s.FaceX * cos - s.FaceY * sin > 0;
				levels.Add(s.TY0);
				levels.Add(s.TY1);
			}
			all.Sort((p, q) => p.TY0.CompareTo(q.TY0));
			for (int i = 0; i < all.Count; ++i)
			{
				for (int j = i + 1; j < all.Count && all[j].TY0 < all[i].TY1; ++j)
				{
					Segment p = all[i], q = all[j];
					float low = Math.Max(p.TY0, q.TY0), high = Math.Min(p.TY1, q.TY1);
					if (high - low < 1e-5f) continue;
					float d0 = p.XAt(low) - q.XAt(low), d1 = p.XAt(high) - q.XAt(high);
					if ((d0 > 1e-5f && d1 < -1e-5f) || (d0 < -1e-5f && d1 > 1e-5f)) levels.Add(low + (high - low) * d0 / (d0 - d1));
				}
			}
			levels.Sort();

			List<Segment> active = new List<Segment>();
			int next = 0;
			float bottom = levels[0];
			for (int k = 1; k < levels.Count; ++k)
			{
				float top = levels[k];
				if (top - bottom < 3e-5f) continue;
				float middle = (bottom + top) * 0.5f;
				while (next < all.Count && all[next].TY0 < middle) active.Add(all[next++]);
				active.RemoveAll(s => s.TY1 < middle);
				active.Sort((p, q) => p.XAt(middle).CompareTo(q.XAt(middle)));
				strips.Add(MakeGaps(active, bottom, top, middle));
				stripTops.Add(top);
				bottom = top;
			}
		}

		List<Gap> MakeGaps(List<Segment> active, float bottom, float top, float middle)
		{
			List<Gap> gaps = new List<Gap>();
			Segment[] left = new Segment[2];
			for (int i = 0; i + 1 < active.Count; ++i)
			{
				Segment l = active[i], r = active[i + 1];
				left[l.Side] = l;
				float lx = l.XAt(middle), rx = r.XAt(middle);
				if (rx - lx < 1e-4f) continue;

				Gap gap = new Gap { Y0 = bottom, Y1 = top, Left = l, Right = r, L0 = l.XAt(bottom), L1 = l.XAt(top), R0 = r.XAt(bottom), R1 = r.XAt(top) };
				for (int side = 0; side < 2; ++side)
				{
					Segment right = null;
					for (int j = i + 1; j < active.Count && right == null; ++j) if (active[j].Side == side) right = active[j];
					gap.NearLeft[side] = left[side];
					gap.NearRight[side] = right;
				}
				if (gaps.Count > 0)
				{
					gap.Previous = gaps[gaps.Count - 1];
					gap.Previous.Next = gap;
				}
				gaps.Add(gap);
			}
			return gaps;
		}

		// Works out which gaps are open space and which are solid. Gaps with no line between them are always the same,
		// so each group only has to be checked once.
		void FindOpenSpace(List<Segment> all)
		{
			const float Thin = 0.004f; // might be a crack in the outline, so don't let these join anything up
			foreach (Gap gap in All()) gap.Seen = false;
			List<Gap> group = new List<Gap>();
			foreach (Gap start in All())
			{
				if (start.Seen) continue;
				start.Seen = true;
				group.Clear();
				group.Add(start);
				Gap biggest = start;
				for (int i = 0; i < group.Count; ++i)
				{
					Gap gap = group[i];
					if (gap.Area > biggest.Area) biggest = gap;
					if (gap.Y1 - gap.Y0 < Thin) continue;
					foreach (List<Gap> others in new[] { gap.Above, gap.Below })
					{
						foreach (Gap other in others)
						{
							if (other.Seen || other.Y1 - other.Y0 < Thin) continue;
							bool above = others == gap.Above;
							float shared = above ? Math.Min(gap.R1, other.R0) - Math.Max(gap.L1, other.L0) : Math.Min(gap.R0, other.R1) - Math.Max(gap.L0, other.L1);
							if (shared < 0.01f) continue;
							other.Seen = true;
							group.Add(other);
						}
					}
				}

				float x = (biggest.L0 + biggest.L1 + biggest.R0 + biggest.R1) * 0.25f, y = (biggest.Y0 + biggest.Y1) * 0.5f;
				bool a = IsOpen(all, 0, x, y), b = IsOpen(all, 1, x, y);
				foreach (Gap gap in group) { gap.Open[0] = a; gap.Open[1] = b; }
			}
		}

		// Adds up how much of the view from this spot is filled by surfaces facing it, less those facing away.
		// That comes to a full circle inside a cabin and nothing inside a solid, even if the outline has gaps in it.
		static bool IsOpen(List<Segment> all, int side, float tx, float ty)
		{
			float x, y;
			Turn(tx, ty, out x, out y);
			double total = 0;
			foreach (Segment s in all) if (s.Side == side) total += Slicer.ViewFrom(s, x, y);
			return total > Math.PI;
		}

		void LinkStrips()
		{
			for (int k = 0; k + 1 < strips.Count; ++k)
			{
				List<Gap> low = strips[k], high = strips[k + 1];
				int j = 0;
				foreach (Gap gap in low)
				{
					while (j < high.Count && high[j].R0 <= gap.L1) ++j;
					for (int n = j; n < high.Count && high[n].L0 < gap.R1; ++n)
					{
						float shared = Math.Min(gap.R1, high[n].R0) - Math.Max(gap.L1, high[n].L0);
						if (shared <= 0) continue;
						gap.CoveredAbove += shared;
						high[n].CoveredBelow += shared;
						if (shared < 0.002f && shared < (gap.R1 - gap.L1) * 0.5f) continue;
						gap.Above.Add(high[n]);
						high[n].Below.Add(gap);
					}
				}
			}
		}

		IEnumerable<Gap> All()
		{
			foreach (List<Gap> strip in strips) foreach (Gap gap in strip) yield return gap;
		}

		Gap NearestToCenter()
		{
			Gap best = null;
			float bestDistance = 0.4f;
			foreach (Gap gap in All())
			{
				if (!gap.Open[0] || !gap.Open[1]) continue;
				float y = Math.Max(gap.Y0, Math.Min(gap.Y1, 0)), t = (y - gap.Y0) / (gap.Y1 - gap.Y0);
				float x = Math.Max(gap.L0 + (gap.L1 - gap.L0) * t, Math.Min(gap.R0 + (gap.R1 - gap.R0) * t, 0));
				float distance = (float)Math.Sqrt(x * x + y * y);
				if (distance < bestDistance) { bestDistance = distance; best = gap; }
			}
			return best;
		}

		// Some hatches sit at the end of a small chamber inside a much bigger cabin: an airlock on the upper deck, say, with
		// another deck below it. Then only that chamber leads on, not everything else that happens to be next to it.
		public bool IsCompartment { get; private set; }

		void StayInCompartments(Gap start)
		{
			const float Bigger = 2.2f;
			if (Math.Max(AreaA, AreaB) < Math.Min(AreaA, AreaB) * Bigger) return;
			int side = AreaA > AreaB ? 0 : 1;
			foreach (Gap gap in All()) gap.Seen = false;
			List<Gap> patch = new List<Gap> { start };
			start.Seen = true;
			float area = 0;
			for (int i = 0; i < patch.Count; ++i)
			{
				Gap gap = patch[i];
				area += gap.Area;
				// not through a wall that faces this way
				if (gap.Left.Side != side || !gap.Left.OpenOnRight) Visit(gap.Previous, g => g.Open[side], patch);
				if (gap.Right.Side != side || gap.Right.OpenOnRight) Visit(gap.Next, g => g.Open[side], patch);
				foreach (Gap other in gap.Above) Visit(other, g => g.Open[side], patch);
				foreach (Gap other in gap.Below) Visit(other, g => g.Open[side], patch);
			}
			if (area > (side == 0 ? AreaA : AreaB) * 0.7f || area < 0.2f) return; // it really is one room
			IsCompartment = true;
			foreach (Gap gap in All()) gap.Open[side] = gap.InCabin[side] = false;
			foreach (Gap gap in patch) gap.Open[side] = gap.InCabin[side] = true;
			if (side == 0) AreaA = area; else AreaB = area;
		}

		float Spread(Gap start, Func<Gap, bool> belongs, Action<Gap> visit)
		{
			foreach (Gap gap in All()) gap.Seen = false;
			List<Gap> patch = Patch(start, belongs);
			float area = 0;
			foreach (Gap gap in patch)
			{
				area += gap.Area;
				if (visit != null) visit(gap);
			}
			return area;
		}

		static List<Gap> Patch(Gap start, Func<Gap, bool> belongs)
		{
			List<Gap> patch = new List<Gap> { start };
			start.Seen = true;
			for (int i = 0; i < patch.Count; ++i)
			{
				Gap gap = patch[i];
				Visit(gap.Previous, belongs, patch);
				Visit(gap.Next, belongs, patch);
				foreach (Gap other in gap.Above) Visit(other, belongs, patch);
				foreach (Gap other in gap.Below) Visit(other, belongs, patch);
			}
			return patch;
		}

		static void Visit(Gap gap, Func<Gap, bool> belongs, List<Gap> patch)
		{
			if (gap == null || gap.Seen || !belongs(gap)) return;
			gap.Seen = true;
			patch.Add(gap);
		}

		// Poles and cables would turn into odd pillars across the joint
		void FillPosts()
		{
			const float Biggest = 0.03f;
			foreach (Gap gap in All()) gap.Seen = false;
			foreach (Gap start in All())
			{
				if (start.Seen || (start.Open[0] && start.Open[1])) continue;
				List<Gap> patch = Patch(start, g => !g.Open[0] || !g.Open[1]);
				float area = 0;
				bool surrounded = true;
				foreach (Gap gap in patch)
				{
					area += gap.Area;
					surrounded &= gap.Previous != null && gap.Next != null
						&& gap.CoveredAbove > (gap.R1 - gap.L1) - 0.002f && gap.CoveredBelow > (gap.R0 - gap.L0) - 0.002f;
				}
				if (!surrounded || area > Biggest) continue;
				foreach (Gap gap in patch) gap.Open[0] = gap.Open[1] = true;
			}
		}

		// Where one cabin is open and the other isn't, the open one keeps its wall. Some walls have holes in them that only
		// a hatch or panel was hiding, so these shapes go behind to close them off. Four corners each.
		public List<Vector2[]>[] Backs { get; private set; }

		List<Vector2[]> FindBacks(int side)
		{
			List<Vector2[]> shapes = new List<Vector2[]>();
			HashSet<Segment> rims = new HashSet<Segment>();
			Dictionary<Segment, KeyValuePair<Gap, Vector2[]>> last = new Dictionary<Segment, KeyValuePair<Gap, Vector2[]>>();
			foreach (Gap gap in All())
			{
				if (!gap.InCabin[side] || gap.InOpening || gap.Open[1 - side]) continue;
				if (gap.Left.Side == side && gap.Left.OpenOnRight) rims.Add(gap.Left);
				if (gap.Right.Side == side && !gap.Right.OpenOnRight) rims.Add(gap.Right);
				Vector2 l0 = Turned(gap.L0, gap.Y0), r0 = Turned(gap.R0, gap.Y0), l1 = Turned(gap.L1, gap.Y1), r1 = Turned(gap.R1, gap.Y1);
				KeyValuePair<Gap, Vector2[]> below;
				if (last.TryGetValue(gap.Left, out below) && below.Key.Right == gap.Right && gap.Y0 - below.Key.Y1 < 1e-4f)
				{
					below.Value[2] = l1; // carries straight on from the strip below
					below.Value[3] = r1;
					last[gap.Left] = new KeyValuePair<Gap, Vector2[]>(gap, below.Value);
					continue;
				}
				Vector2[] shape = { l0, r0, l1, r1 };
				shapes.Add(shape);
				last[gap.Left] = new KeyValuePair<Gap, Vector2[]>(gap, shape);
			}
			if (Rims == null) Rims = new List<Segment>[2];
			Rims[side] = new List<Segment>(rims);
			return shapes;
		}

		static Vector2 Turned(float tx, float ty)
		{
			float x, y;
			Turn(tx, ty, out x, out y);
			return new Vector2(x, y);
		}

		void FindEdges()
		{
			// an edge usually runs through many strips, so keep extending the last piece of it
			Dictionary<Segment, int>[] last = { new Dictionary<Segment, int>(), new Dictionary<Segment, int>() };
			for (int k = 0; k < strips.Count; ++k)
			{
				foreach (Gap gap in strips[k])
				{
					if (!gap.InOpening) continue;
					if (gap.Previous == null || !gap.Previous.InOpening) AddEdge(gap, Beyond(gap, g => g.Previous), gap.Left, gap.NearLeft, 1, last[0]);
					if (gap.Next == null || !gap.Next.InOpening) AddEdge(gap, Beyond(gap, g => g.Next), gap.Right, gap.NearRight, -1, last[1]);
				}
				AddLevelEdges(k);
			}
			BlendSpecks();
			for (int i = 0; i < Edges.Count; ++i)
			{
				Edge e = Edges[i];
				minX = Math.Min(minX, Math.Min(e.X0, e.X1)); maxX = Math.Max(maxX, Math.Max(e.X0, e.X1));
				minY = Math.Min(minY, Math.Min(e.Y0, e.Y1)); maxY = Math.Max(maxY, Math.Max(e.Y0, e.Y1));
			}
		}

		// What's on the other side of an edge. The two outlines are often a few millimetres apart, and a sliver like that
		// doesn't count as a cabin carrying on.
		static Gap Beyond(Gap gap, Func<Gap, Gap> next)
		{
			Gap beyond = next(gap);
			while (beyond != null && !beyond.InOpening && IsSliver(beyond)) beyond = next(beyond);
			return beyond != null && beyond.InOpening ? next(gap) : beyond;
		}

		// Where a rib touches a wall there can be an edge of a few millimetres that faces somewhere else entirely, which would
		// show up as a bright line across the joint
		void BlendSpecks()
		{
			const float Tiny = 0.012f, Beside = 0.012f;
			for (int i = 0; i < Edges.Count; ++i)
			{
				Edge speck = Edges[i];
				if (Size(speck) > Tiny) continue;
				int best = -1;
				float nearest = Beside;
				for (int k = 0; k < Edges.Count; ++k)
				{
					if (Size(Edges[k]) <= Tiny) continue;
					float distance = Segment.Distance((speck.X0 + speck.X1) * 0.5f, (speck.Y0 + speck.Y1) * 0.5f, Edges[k].X0, Edges[k].Y0, Edges[k].X1, Edges[k].Y1);
					if (distance < nearest) { nearest = distance; best = k; }
				}
				if (best < 0) continue;
				Edge wall = Edges[best];
				speck.IsSpeck = true;
				speck.LitX = wall.FaceX;
				speck.LitY = wall.FaceY;
				if (wall.A != null) speck.A = wall.A;
				if (wall.B != null) speck.B = wall.B;
				Edges[i] = speck;
			}
		}

		public static float Size(Edge e) { return (float)Math.Sqrt((e.X1 - e.X0) * (e.X1 - e.X0) + (e.Y1 - e.Y0) * (e.Y1 - e.Y0)); }

		const float Close = 0.03f, Touching = 0.006f;

		// Between two surfaces that run side by side. Near a corner two lines get close as well, but there they face different ways.
		static bool IsSliver(Gap gap)
		{
			return (gap.R0 - gap.L0 + gap.R1 - gap.L1) * 0.5f * Math.Max(gap.Left.Across, gap.Right.Across) < (IsAlongside(gap.Left, gap.Right) ? Close : Touching);
		}

		static bool IsAlongside(Segment a, Segment b) { return Math.Abs(a.FaceX * b.FaceX + a.FaceY * b.FaceY) > 0.8f; }

		static bool IsSameSurface(Segment near, Segment line, float x, float middle)
		{
			return near != null && Math.Abs(near.XAt(middle) - x) * Math.Max(near.Across, line.Across) < (IsAlongside(near, line) ? Close : Touching);
		}

		void AddEdge(Gap gap, Gap beyond, Segment line, Segment[] near, int facing, Dictionary<Segment, int> last)
		{
			float middle = (gap.Y0 + gap.Y1) * 0.5f, x = line.XAt(middle);
			Edge edge = new Edge { SolidA = beyond == null || !beyond.Open[0], SolidB = beyond == null || !beyond.Open[1] };
			if (IsSameSurface(near[0], line, x, middle)) edge.A = near[0];
			if (IsSameSurface(near[1], line, x, middle)) edge.B = near[1];
			// whatever small ribs are in between, a cabin with a surface of its own right here ends here
			edge.SolidA |= edge.A != null;
			edge.SolidB |= edge.B != null;
			if (edge.A != null && Math.Abs(edge.A.XAt(middle) - x) < 0.001f) line = edge.A;

			Turn(line.XAt(gap.Y0), gap.Y0, out edge.X0, out edge.Y0);
			Turn(line.XAt(gap.Y1), gap.Y1, out edge.X1, out edge.Y1);
			SetFacing(ref edge, facing * cos, -facing * sin);

			int index;
			if (last.TryGetValue(line, out index))
			{
				Edge before = Edges[index];
				if (before.A == edge.A && before.B == edge.B && before.SolidA == edge.SolidA && before.SolidB == edge.SolidB
					&& Math.Abs(before.X1 - edge.X0) + Math.Abs(before.Y1 - edge.Y0) < 5e-4f)
				{
					before.X1 = edge.X1;
					before.Y1 = edge.Y1;
					Edges[index] = before;
					return;
				}
			}
			last[line] = Edges.Count;
			Edges.Add(edge);
		}

		// Where an outline has a hole in it, a strip can end without a line above or below. Close it off.
		void AddLevelEdges(int k)
		{
			foreach (Gap gap in strips[k])
			{
				if (!gap.InOpening) continue;
				CloseOff(gap.L1, gap.R1, gap.Y1, k + 1 < strips.Count ? strips[k + 1] : null, true);
				CloseOff(gap.L0, gap.R0, gap.Y0, k > 0 ? strips[k - 1] : null, false);
			}
		}

		void CloseOff(float from, float to, float y, List<Gap> others, bool above)
		{
			float x = from;
			if (others != null)
			{
				foreach (Gap other in others)
				{
					if (!other.InOpening) continue;
					float l = above ? other.L0 : other.L1, r = above ? other.R0 : other.R1;
					if (r <= x) continue;
					if (l >= to) break;
					if (l > x) AddLevelEdge(x, l, y, above);
					x = Math.Max(x, r);
				}
			}
			if (x < to) AddLevelEdge(x, to, y, above);
		}

		void AddLevelEdge(float from, float to, float y, bool above)
		{
			if (to - from < 0.004f) return;
			Edge edge = new Edge { SolidA = true, SolidB = true };
			Turn(from, y, out edge.X0, out edge.Y0);
			Turn(to, y, out edge.X1, out edge.Y1);
			SetFacing(ref edge, above ? -sin : sin, above ? -cos : cos);
			Edges.Add(edge);
		}

		static void Turn(float tx, float ty, out float x, out float y)
		{
			x = tx * cos + ty * sin;
			y = -tx * sin + ty * cos;
		}

		// roughly points into the opening; this makes it exactly square to the edge
		static void SetFacing(ref Edge edge, float roughX, float roughY)
		{
			float dx = edge.X1 - edge.X0, dy = edge.Y1 - edge.Y0, length = (float)Math.Sqrt(dx * dx + dy * dy);
			if (length < 1e-9f) { edge.FaceX = roughX; edge.FaceY = roughY; return; }
			float nx = dy / length, ny = -dx / length;
			float sign = nx * roughX + ny * roughY < 0 ? -1 : 1;
			edge.FaceX = nx * sign;
			edge.FaceY = ny * sign;
		}

		// ---- asking about a point ----

		public bool Contains(float x, float y)
		{
			float tx = x * cos - y * sin, ty = x * sin + y * cos;
			int k = stripTops.BinarySearch(ty);
			if (k < 0) k = ~k;
			if (k >= strips.Count) return false;
			foreach (Gap gap in strips[k])
			{
				if (!gap.InOpening || ty < gap.Y0) continue;
				float t = (ty - gap.Y0) / (gap.Y1 - gap.Y0);
				if (tx >= gap.L0 + (gap.L1 - gap.L0) * t && tx <= gap.R0 + (gap.R1 - gap.R0) * t) return true;
			}
			return false;
		}

		void MeasureDistances()
		{
			for (int y = 0; y < Grid.Size; ++y)
			for (int x = 0; x < Grid.Size; ++x)
			{
				float px = Grid.Center(x), py = Grid.Center(y), best = float.MaxValue;
				List<int> near = null;
				for (int i = 0; i < Edges.Count; ++i)
				{
					Edge e = Edges[i];
					float d = Segment.Distance(px, py, e.X0, e.Y0, e.X1, e.Y1);
					if (d < best) best = d;
					if (d < 0.16f) { if (near == null) near = new List<int>(); near.Add(i); }
				}
				nearby[y * Grid.Size + x] = near;
				distance[y * Grid.Size + x] = Contains(px, py) ? -best : best;
			}
		}

		// Negative inside the opening. Exact close to its edges, so they come out straight.
		public float DistanceAt(float x, float y)
		{
			float rough = Grid.Sample(distance, x, y);
			int cx = Grid.Index(x), cy = Grid.Index(y);
			if (Math.Abs(rough) > 0.08f || !Grid.Inside(cx, cy)) return rough;
			List<int> near = nearby[cy * Grid.Size + cx];
			if (near == null) return rough;
			float best = float.MaxValue;
			foreach (int i in near)
			{
				Edge e = Edges[i];
				best = Math.Min(best, Segment.Distance(x, y, e.X0, e.Y0, e.X1, e.Y1));
			}
			return Contains(x, y) ? -best : best;
		}

		public bool MightTouch(Vector3 a, Vector3 b, Vector3 c, float margin)
		{
			return Math.Max(a.x, Math.Max(b.x, c.x)) > minX - margin && Math.Min(a.x, Math.Min(b.x, c.x)) < maxX + margin
				&& Math.Max(a.y, Math.Max(b.y, c.y)) > minY - margin && Math.Min(a.y, Math.Min(b.y, c.y)) < maxY + margin;
		}

		// The strips are only needed while cutting. Keeps enough to cut again later.
		public void ForgetDetails()
		{
			foreach (Gap gap in All())
			{
				gap.NearLeft = gap.NearRight = null;
				gap.Left = gap.Right = null;
				gap.Above.Clear();
				gap.Below.Clear();
			}
		}
	}

	// The surfaces that run across the joint. One of these per cabin, since each uses its own cabin's textures.
	// The last bit of a chamber before the wall with the hatch: corners, trims and all. The passage gets it back at its far end.
	class EndPiece
	{
		public readonly List<Vector3> Points = new List<Vector3>(), Normals = new List<Vector3>();
		public readonly List<Vector2> UV = new List<Vector2>(), Light = new List<Vector2>(); // the second one is painted-on lighting
		public readonly Dictionary<int, List<int>> Triangles = new Dictionary<int, List<int>>(); // by look
		public List<Vector2> Mouth; // its shape right at the end
		public float Depth; // where it ends
		public float Shift; // how far out it goes
		public string Report = ""; // for testing

		class Corner { public Vector3 At, Normal; public Vector2 UV, Light; }

		// Adds a triangle, or as much of it as is between two depths
		public void Add(int look, float outward, float from, float to, Vector3[] at, Vector3[] normals, Vector2[] uv, Vector2[] light)
		{
			List<Corner> shape = new List<Corner>();
			for (int i = 0; i < 3; ++i) shape.Add(new Corner { At = at[i], Normal = normals[i], UV = uv[i], Light = light[i] });
			shape = Clip(Clip(shape, outward, -from), -outward, to);
			if (shape.Count < 3) return;
			List<int> triangles;
			if (!Triangles.TryGetValue(look, out triangles)) Triangles.Add(look, triangles = new List<int>());
			int first = Points.Count;
			foreach (Corner c in shape) { Points.Add(c.At); Normals.Add(c.Normal.normalized); UV.Add(c.UV); Light.Add(c.Light); }
			for (int i = 2; i < shape.Count; ++i) { triangles.Add(first); triangles.Add(first + i - 1); triangles.Add(first + i); }
		}

		// Keeps what has z * way + offset above zero
		static List<Corner> Clip(List<Corner> shape, float way, float offset)
		{
			List<Corner> kept = new List<Corner>();
			for (int i = 0; i < shape.Count; ++i)
			{
				Corner a = shape[i], b = shape[(i + 1) % shape.Count];
				float da = a.At.z * way + offset, db = b.At.z * way + offset;
				if (da >= 0) kept.Add(a);
				if ((da > 0 && db < 0) || (da < 0 && db > 0))
				{
					float t = da / (da - db);
					kept.Add(new Corner { At = a.At + (b.At - a.At) * t, Normal = a.Normal + (b.Normal - a.Normal) * t, UV = a.UV + (b.UV - a.UV) * t, Light = a.Light + (b.Light - a.Light) * t });
				}
			}
			return kept;
		}

		// Whether it goes all the way around at this depth. Also hands back its shape there.
		public bool IsClosedAt(float depth, float outward, Opening opening, out List<Vector2> shape)
		{
			List<Segment> lines = new List<Segment>();
			Vector3[] points = Points.ToArray();
			foreach (List<int> part in Triangles.Values) Slicer.Add(lines, 0, outward, depth, 0, points, part.ToArray(), null, null);
			List<Vector2> corners = new List<Vector2>();
			foreach (Segment s in lines) { corners.Add(new Vector2(s.X0, s.Y0)); corners.Add(new Vector2(s.X1, s.Y1)); }
			shape = null;
			if (corners.Count < 6) return false;
			Vector2 middle = Vector2.zero;
			foreach (Opening.Edge edge in opening.Edges) middle += new Vector2(edge.X0 + edge.X1, edge.Y0 + edge.Y1) * (0.5f / opening.Edges.Count);
			const int Ways = 48;
			int hits = 0;
			for (int i = 0; i < Ways; ++i)
			{
				double angle = (i + 0.37) * 2 * Math.PI / Ways;
				float wx = (float)Math.Cos(angle), wy = (float)Math.Sin(angle);
				foreach (Segment s in lines)
				{
					float ax = s.X0 - middle.x, ay = s.Y0 - middle.y, dx = s.X1 - s.X0, dy = s.Y1 - s.Y0, cross = wx * dy - wy * dx;
					if (Math.Abs(cross) < 1e-9f) continue;
					float distance = (ax * dy - ay * dx) / cross, on = (ax * wy - ay * wx) / cross;
					if (distance > 0 && on > -0.002f && on < 1.002f) { ++hits; break; }
				}
			}
			shape = Slicer.Hull(corners);
			Report += " " + hits + "/" + Ways + " at " + depth.ToString("0.000") + " (" + lines.Count + " lines)";
			return hits >= Ways - 2 && shape.Count >= 4;
		}
	}

	class Lining
	{
		public readonly List<Vector3> Points = new List<Vector3>();
		public readonly List<Vector3> Normals = new List<Vector3>();
		public readonly List<Vector2> UV = new List<Vector2>(), Light = new List<Vector2>(); // the second one is painted-on lighting
		public readonly Dictionary<int, List<int>> Triangles = new Dictionary<int, List<int>>(); // by look
		public readonly List<Vector3> SolidPoints = new List<Vector3>(); // what kerbals bump into
		public readonly List<int> SolidTriangles = new List<int>();

		const float SolidOverlap = 0.14f; // reaches further into the cabin than what you see, so there's no crack to fall through

		public static Lining[] Make(Opening opening, EndView a, EndView b, List<Segment> outlineA, List<Segment> outlineB, EndPiece endA = null, EndPiece endB = null)
		{
			Lining[] linings = { new Lining(), new Lining() };
			EndView[] views = { a, b };
			List<Segment>[] outlines = { outlineA, outlineB };
			EndPiece[] ends = { endA, endB };
			if (opening.IsCompartment) for (int side = 0; side < 2; ++side) linings[side].AddFrame(opening, views[side], side);
			for (int side = 0; side < 2; ++side)
			{
				if (ends[side] == null) continue;
				Lining mouth = linings[1 - side];
				float outward = views[side].Outward;
				foreach (Opening.Edge edge in opening.Edges) if (!(side == 0 ? edge.SolidA : edge.SolidB) || (edge.SolidA && edge.SolidB)) ends[side] = null;
				if (ends[side] == null || mouth.mouthShape == null) { ends[side] = null; continue; }
				// the end piece goes right behind the other cabin's frame, and the middle gets stretched to reach it
				float stop = (mouth.mouthDepth + 0.006f) * views[1 - side].Outward;
				ends[side].Shift = stop - ends[side].Depth * outward;
				if (ends[side].Shift * outward < 0.02f) { ends[side] = null; continue; }
				linings[side].AddEnd(ends[side], mouth.mouthShape, stop, mouth.mouthFront, outward);
			}
			foreach (Opening.Edge edge in opening.Edges)
			{
				if (edge.SolidA && edge.SolidB)
				{
					// both cabins end here, so they meet in the middle
					AddStrip(linings, views, outlines, edge, 0, edge.A ?? edge.B, 0);
					AddStrip(linings, views, outlines, edge, 1, edge.B ?? edge.A, 0);
				}
				else
				{
					// the other cabin carries on past this edge and still has its wall there, so run up to that
					int owner = edge.SolidA ? 0 : 1;
					Segment line = (owner == 0 ? edge.A : edge.B) ?? edge.A ?? edge.B;
					if (opening.IsCompartment) AddUpToWall(linings, views, outlines, edge, owner, line, ends[owner]);
					else foreach (EndView.RimPart part in views[1 - owner].RimAlong(edge.X0, edge.Y0, edge.X1, edge.Y1, edge.FaceX, edge.FaceY))
					{
						Opening.Edge piece = edge;
						piece.X0 = edge.X0 + (edge.X1 - edge.X0) * part.From; piece.Y0 = edge.Y0 + (edge.Y1 - edge.Y0) * part.From;
						piece.X1 = edge.X0 + (edge.X1 - edge.X0) * part.To; piece.Y1 = edge.Y0 + (edge.Y1 - edge.Y0) * part.To;
						float outwards = views[1 - owner].Outward;
						if (float.IsNaN(part.Depth0)) AddUpToWall(linings, views, outlines, piece, owner, line, null);
						else AddStrip(linings, views, outlines, piece, owner, line, part.Depth0 * outwards, part.Depth1 * outwards, 0.006f); // it fits, so what's behind it doesn't have to reach far
					}
				}
			}
			for (int side = 0; side < 2; ++side)
			{
				Vector3 facing = new Vector3(0, 0, -views[side].Outward);
				// what closes the hole next to a chamber is one panel, so it gets one colour
				Segment plain = null;
				float largest = 0;
				if (opening.IsCompartment) foreach (Vector2[] shape in opening.Backs[side])
				{
					float size = Math.Abs((shape[1].x - shape[0].x) * (shape[2].y - shape[0].y) - (shape[1].y - shape[0].y) * (shape[2].x - shape[0].x));
					if (size <= largest) continue;
					largest = size;
					plain = Nearest(outlines, side, (shape[0].x + shape[3].x) * 0.5f, (shape[0].y + shape[3].y) * 0.5f);
				}
				foreach (Vector2[] shape in opening.Backs[side])
				{
					Segment look = plain ?? Nearest(outlines, side, (shape[0].x + shape[3].x) * 0.5f, (shape[0].y + shape[3].y) * 0.5f);
					Lining lining = linings[look == null ? side : look.Side];
					int first = lining.Points.Count;

					// just behind the furthest bit of wall here
					float depth = FurthestWall(views[side], shape);
					if (opening.IsCompartment) depth = Math.Min(depth, views[side].WallDepth); // the wall itself, not whatever is behind the hole
					depth = Math.Min(depth + 0.01f, 0) * views[side].Outward;
					foreach (Vector2 corner in shape)
					{
						lining.Points.Add(new Vector3(corner.x, corner.y, depth));
						lining.Normals.Add(facing);
						lining.UV.Add(look == null ? Vector2.zero : look.UV0);
						lining.Light.Add(look == null ? Vector2.zero : look.Light0);
					}
					Quad(lining.Points, lining.TrianglesFor(look == null ? -1 : look.Look), first, facing);
				}
			}
			// the hatch also filled a bit of floor in front of it, or whatever surface was next to it
			if (opening.IsCompartment)
			{
				for (int side = 0; side < 2; ++side)
				{
					foreach (Segment line in opening.Rims[side])
					{
						if (line.Look < 0) continue; // (in flight, cabins can be upside down in here)
						int parts = Math.Max(1, (int)Math.Ceiling(Length(line) / 0.04f)), from = -1;
						for (int i = 0; i <= parts; ++i)
						{
							float t = (i + 0.5f) / parts;
							bool isNear = i < parts && views[side].IsNearHatch(line.X0 + (line.X1 - line.X0) * t, line.Y0 + (line.Y1 - line.Y0) * t);
							if (isNear && from < 0) from = i;
							if (isNear || from < 0) continue;
							linings[side].AddSill(line, from / (float)parts, i / (float)parts, views[side]);
							from = -1;
						}
					}
				}
			}
			return linings;
		}

		// Looks all over the shape, since a wall can step back in the middle of it
		static float FurthestWall(EndView view, Vector2[] shape)
		{
			const float Step = 0.03f;
			int across = 1 + (int)Math.Ceiling(Math.Max((shape[1] - shape[0]).magnitude, (shape[3] - shape[2]).magnitude) / Step), along = 1 + (int)Math.Ceiling(Math.Max((shape[2] - shape[0]).magnitude, (shape[3] - shape[1]).magnitude) / Step);
			float depth = float.MinValue;
			for (int i = 0; i <= across; ++i)
			{
				Vector2 low = shape[0] + (shape[1] - shape[0]) * (i / (float)across), high = shape[2] + (shape[3] - shape[2]) * (i / (float)across);
				for (int k = 0; k <= along; ++k)
				{
					Vector2 p = low + (high - low) * (k / (float)along);
					depth = Math.Max(depth, view.WallDepthAt(p.x, p.y));
				}
			}
			return depth;
		}

		// ---- from one shape to another ----

		// "pictureOf" gives the texture of a surface, to see which of the two cabins' surfaces can be carried on best
		public static Lining[] Make(Taper taper, EndView a, EndView b, List<Segment> outlineA, List<Segment> outlineB, Func<Segment, Picture> pictureOf, Fade fade = null)
		{
			const int Floor = 0, Ceiling = 1, Walls = 2; // walls each go by themselves
			const float Narrow = 0.03f;
			Lining[] linings = { new Lining(), new Lining() };
			List<Segment>[] outlines = { outlineA, outlineB };
			float[] z = { a.SliceDepth * a.Outward, b.SliceDepth * b.Outward };
			int count = taper.Ribs.Count;
			Vector3[][] panels = new Vector3[count][];
			Vector3[] facing = new Vector3[count];
			Segment[][] looks = new Segment[count][];
			int[] groups = new int[count];
			float[][] rough = { new float[count + Walls], new float[count + Walls] };
			for (int i = 0; i < count; ++i)
			{
				Taper.Rib one = taper.Ribs[i], two = taper.Ribs[(i + 1) % count];
				Vector3[] p = panels[i] = new[] { new Vector3(one.A.x, one.A.y, z[0]), new Vector3(two.A.x, two.A.y, z[0]), new Vector3(one.B.x, one.B.y, z[1]), new Vector3(two.B.x, two.B.y, z[1]) };
				Vector2 along = two.A - one.A + two.B - one.B;
				Vector3 inwards = new Vector3(-along.y, along.x, 0).normalized; // they go around anticlockwise
				Vector3 normal = Vector3.Cross(p[1] - p[0] + p[3] - p[2], p[2] - p[0] + p[3] - p[1]).normalized;
				facing[i] = Vector3.Dot(normal, inwards) < 0 ? normal * -1 : normal;
				groups[i] = inwards.y > 0.92f || inwards.y < -0.92f ? (IsHigh(p, taper) ? Ceiling : Floor) : Math.Abs(inwards.y) > 0.7f && IsHigh(p, taper) ? Ceiling : Walls + i;

				looks[i] = new[] { NearestFacing(outlines[0], (p[0] + p[1]) * 0.5f, inwards), NearestFacing(outlines[1], (p[2] + p[3]) * 0.5f, inwards) };
			}
			Segment[][] nearest = Array.ConvertAll(looks, pair => new[] { pair[0], pair[1] });
			for (int i = 0; i < count; ++i)
			{
				Vector3[] p = panels[i];
				float wide = Math.Max((p[1] - p[0]).magnitude, (p[3] - p[2]).magnitude), far = (p[2] + p[3] - p[0] - p[1]).magnitude * 0.5f;
				for (int side = 0; side < 2; ++side)
				{
					float best = Mismatch(looks[i][side], nearest[i][1 - side], far, pictureOf);
					// one that starts as a point only sees a single spot of the texture, often a dark corner. The ones beside it know better.
					if ((p[side * 2 + 1] - p[side * 2]).magnitude < Narrow)
					{
						foreach (int beside in new[] { (i + count - 1) % count, (i + 1) % count })
						{
							if ((groups[i] >= Walls) != (groups[beside] >= Walls)) continue;
							float other = Mismatch(nearest[beside][side], nearest[i][1 - side], far, pictureOf);
							if (other >= best) continue;
							best = other;
							looks[i][side] = nearest[beside][side];
						}
					}
					rough[side][groups[i]] += best * wide;
				}
			}
			for (int i = 0; i < count; ++i)
			{
				// the floor and the ceiling get the look of one cabin all over, the one that fits best
				int side = rough[0][groups[i]] < rough[1][groups[i]] ? 0 : 1;
				Vector3[] p = panels[i];
				Vector3 n0 = SmoothNormal(panels, facing, groups, i, 0), n1 = SmoothNormal(panels, facing, groups, i, 1);
				if (fade != null) linings[0].AddFade(fade, i, p, facing[i], new[] { Outwards(panels, i, 0), Outwards(panels, i + 1, 0), Outwards(panels, i, 2), Outwards(panels, i + 1, 2) });
				else if (side == 0) linings[0].AddSlant(looks[i][0], p[0], p[1], p[2], p[3], facing[i], n0, n1);
				else linings[1].AddSlant(looks[i][1], p[2], p[3], p[0], p[1], facing[i], n0, n1);

				// a band around each end, in case there's a hairline crack where it starts. (Painted ones have their own.)
				if (fade == null)
				{
					linings[0].AddBand(looks[i][0], p[0], p[1], facing[i], -a.Outward);
					linings[1].AddBand(looks[i][1], p[2], p[3], facing[i], -b.Outward);
				}

				Vector3 deeperA = new Vector3(0, 0, -a.Outward * SolidOverlap), deeperB = new Vector3(0, 0, -b.Outward * SolidOverlap);
				linings[0].AddSolid(p[0] + deeperA, p[1] + deeperA, p[0], p[1], facing[i]);
				linings[0].AddSolid(p[0], p[1], p[2], p[3], facing[i]);
				linings[1].AddSolid(p[2], p[3], p[2] + deeperB, p[3] + deeperB, facing[i]);
			}
			return linings;
		}

		// The panels go from one cabin's edge to the other's: two corners at the first one, then two at the other
		public static Fade Trace(Taper taper, EndView a, EndView b, Func<int, float, List<Segment>> slice, Func<int, int, Picture> pictureOf)
		{
			const float Short = 0.004f; // too short to tell which way it faces
			int count = taper.Ribs.Count;
			float z0 = a.SliceDepth * a.Outward, z1 = b.SliceDepth * b.Outward;
			Vector3[][] panels = new Vector3[count][];
			Vector2[][] inwards = new Vector2[count][];
			for (int i = 0; i < count; ++i)
			{
				Taper.Rib one = taper.Ribs[i], two = taper.Ribs[(i + 1) % count];
				panels[i] = new[] { new Vector3(one.A.x, one.A.y, z0), new Vector3(two.A.x, two.A.y, z0), new Vector3(one.B.x, one.B.y, z1), new Vector3(two.B.x, two.B.y, z1) };
				Vector2 alongA = two.A - one.A, alongB = two.B - one.B, both = alongA + alongB;
				if (alongA.magnitude < Short) alongA = both;
				if (alongB.magnitude < Short) alongB = both;
				inwards[i] = new[] { new Vector2(-alongA.y, alongA.x).normalized, new Vector2(-alongB.y, alongB.x).normalized };
			}
			return Fade.Trace(panels, inwards, slice, pictureOf);
		}

		public const int FadeLook = -3; // painted for this joint, see Fade.cs

		// Behind the corner where a panel starts, as far as it takes to be one metre behind both the panels there. "end" is 0 for
		// the first cabin's side and 2 for the other's.
		static Vector2 Outwards(Vector3[][] panels, int i, int end)
		{
			const float Short = 0.002f;
			int count = panels.Length;
			Vector2 before = Vector2.zero, after = Vector2.zero;
			for (int n = 0; n < count && after == Vector2.zero; ++n)
			{
				Vector3[] p = panels[(i + n) % count];
				Vector2 along = p[end + 1] - p[end];
				if (along.magnitude > Short) after = new Vector2(along.y, -along.x).normalized;
			}
			for (int n = 1; n <= count && before == Vector2.zero; ++n)
			{
				Vector3[] p = panels[((i - n) % count + count) % count];
				Vector2 along = p[end + 1] - p[end];
				if (along.magnitude > Short) before = new Vector2(along.y, -along.x).normalized;
			}
			Vector2 both = (before + after).normalized;
			return both * (1 / Math.Max(0.4f, both.x * after.x + both.y * after.y));
		}

		// The two never fit to the last millimetre, and daylight would come through. So there's more at both ends, all of it out of
		// sight: a lip that goes on behind the cabin's own wall, a rim that stands out from the edge, and a tiny step inwards.
		void AddFade(Fade fade, int panel, Vector3[] p, Vector3 facing, Vector2[] behind)
		{
			const float Wide = 0.15f, Step = 0.0015f;
			const int Long = 8;
			int across = Math.Max(1, (int)Math.Ceiling(Math.Max((p[1] - p[0]).magnitude, (p[3] - p[2]).magnitude) / Wide));
			for (int i = 0; i < across; ++i)
			{
				float s0 = i / (float)across, s1 = (i + 1) / (float)across;
				for (int j = 0; j < Long; ++j) AddPatch(fade, panel, p, behind, s0, s1, j / (float)Long, (j + 1) / (float)Long, Vector2.zero, Vector2.zero, facing);
				for (int end = 0; end < 2; ++end)
				{
					float toCabin = (p[0].z < p[2].z) == (end == 0) ? -1 : 1;
					AddPatch(fade, panel, p, behind, s0, s1, end, end, Vector2.zero, new Vector2(0.004f, 0.012f * toCabin), facing);
					AddPatch(fade, panel, p, behind, s0, s1, end, end, new Vector2(0, -Step * toCabin), new Vector2(0.035f, -Step * toCabin), new Vector3(0, 0, toCabin));
					AddPatch(fade, panel, p, behind, s0, s1, end, end, Vector2.zero, new Vector2(-Step, 0), new Vector3(0, 0, -toCabin));
					float over = fade.Over(panel, end);
					int rows = (int)Math.Ceiling(over / 0.05f);
					for (int j = 0; j < rows; ++j) AddOver(fade, panel, end, s0, s1, over * j / rows, over * (j + 1) / rows, p[end * 2].z, toCabin);
				}
			}
			AddShade(p, behind);
		}

		// Paint on the cabin's own wall
		void AddOver(Fade fade, int panel, int side, float s0, float s1, float into0, float into1, float z, float toCabin)
		{
			const float Thick = 0.0015f;
			int first = Points.Count;
			Vector2 face = Vector2.zero;
			for (int n = 0; n < 4; ++n)
			{
				Vector2 at, uv;
				Vector3 normal;
				float into = n < 2 ? into0 : into1;
				fade.OnWall(panel, n % 2 == 0 ? s0 : s1, side, into, out at, out face, out uv, out normal);
				Points.Add(new Vector3(at.x + face.x * Thick, at.y + face.y * Thick, z + toCabin * into));
				Normals.Add(normal);
				UV.Add(uv);
				Light.Add(Vector2.zero);
			}
			Quad(Points, TrianglesFor(FadeLook), first, new Vector3(face.x, face.y, 0));
		}

		// Keeps the sun out: a surface behind the painted one that only casts a shadow, and goes on a bit behind both cabins' walls
		public readonly List<Vector3> ShadePoints = new List<Vector3>();
		public readonly List<int> ShadeTriangles = new List<int>();

		void AddShade(Vector3[] p, Vector2[] behind)
		{
			const float Behind = 0.015f, Touching = 0.002f, On = 0.03f, Out = 0.1f; // the ends stand out: what keeps the sun out of the cabins themselves is a bit further out
			float on = p[0].z < p[2].z ? -On : On;
			int first = ShadePoints.Count;
			for (int i = 0; i < 6; ++i)
			{
				for (int n = 0; n < 2; ++n)
				{
					int corner = (i < 3 ? 0 : 2) + n;
					float far = i == 0 || i == 5 ? Out : i == 1 || i == 4 ? Touching : Behind;
					ShadePoints.Add(p[corner] + new Vector3(behind[corner].x * far, behind[corner].y * far, i < 2 ? on : i > 3 ? -on : 0));
				}
			}
			Vector3 away = new Vector3(behind[0].x + behind[1].x, behind[0].y + behind[1].y, 0);
			for (int i = 0; i < 5; ++i)
			{
				Vector3 facing = i == 0 || i == 4 ? Vector3.forward : away;
				Quad(ShadePoints, ShadeTriangles, first + 2 * i, facing); // from both sides
				Quad(ShadePoints, ShadeTriangles, first + 2 * i, facing * -1);
			}
		}

		// From s0 to s1 along the wall, from far0 to far1 towards the other cabin. The offsets are how far behind the surface, and how far along z.
		void AddPatch(Fade fade, int panel, Vector3[] p, Vector2[] behind, float s0, float s1, float far0, float far1, Vector2 offset0, Vector2 offset1, Vector3 facing)
		{
			int first = Points.Count;
			for (int n = 0; n < 4; ++n)
			{
				float s = n % 2 == 0 ? s0 : s1, far = n < 2 ? far0 : far1;
				Vector2 offset = n < 2 ? offset0 : offset1, uv;
				Vector3 a = p[0] * (1 - s) + p[1] * s, b = p[2] * (1 - s) + p[3] * s, normal;
				int end = far < 0.5f ? 0 : 2;
				Vector2 outwards = (behind[end] * (1 - s) + behind[end + 1] * s) * offset.x;
				fade.Corner(panel, s, far, out uv, out normal);
				Points.Add(a * (1 - far) + b * far + new Vector3(outwards.x, outwards.y, offset.y));
				Normals.Add(normal);
				UV.Add(uv);
				Light.Add(Vector2.zero);
			}
			Quad(Points, TrianglesFor(FadeLook), first, facing);
		}

		// The floor and the ceiling are lit as one surface. By themselves, narrow panels in a corner would show up as dark wedges.
		static Vector3 SmoothNormal(Vector3[][] panels, Vector3[] facing, int[] groups, int panel, int end)
		{
			const float Around = 0.2f;
			Vector3 at = (panels[panel][end] + panels[panel][end + 2]) * 0.5f, sum = Vector3.zero;
			for (int i = 0; i < panels.Length; ++i)
			{
				if (groups[i] != groups[panel]) continue;
				Vector3 a = (panels[i][0] + panels[i][2]) * 0.5f, b = (panels[i][1] + panels[i][3]) * 0.5f;
				float far = Segment.Distance(at.x, at.y, a.x, a.y, b.x, b.y) / Around;
				sum += facing[i] * ((b - a).magnitude * (float)Math.Exp(-far * far));
			}
			return sum.sqrMagnitude < 1e-8f ? facing[panel] : sum.normalized;
		}

		static bool IsHigh(Vector3[] panel, Taper taper) { return (panel[0].y + panel[1].y + panel[2].y + panel[3].y) * 0.25f > taper.Middle.y; }

		// How far off a surface's colours would be if it ran on into the other cabin: from what it looks like where it starts,
		// and from what it meets on the other side
		static float Mismatch(Segment line, Segment other, float length, Func<Segment, Picture> pictureOf)
		{
			const int Samples = 12;
			Picture picture = line == null || line.Look < 0 ? null : pictureOf(line);
			if (picture == null) return 9;
			Vector3 start = ColourAtEdge(line, picture), meets = start;
			Picture there = other == null || other.Look < 0 ? null : pictureOf(other);
			if (there != null) meets = ColourAtEdge(other, there);
			float total = 0, bright = 0;
			for (int i = 1; i <= Samples; ++i)
			{
				float far = i / (float)Samples;
				Vector3 colour = Vector3.zero;
				foreach (float beside in Across) colour += picture.At(line.PanelAt(beside, far, length)) * (1f / Across.Length);
				bright += (colour.x + colour.y + colour.z) / 3 / Samples;
				total += (colour - start).magnitude / Samples + (colour - meets).magnitude * far * far / Samples;
			}
			// painted-on light has shadows in it that belong where they are, so it doesn't carry on well
			// and dark corners behind furniture were never meant to be seen
			const float Dark = 0.3f;
			return total + (line.Repeats || line.Onwards > 0.02f ? 0 : 0.02f) + (line.HasLight ? 0.3f : 0) + Math.Max(0, Dark - bright) * 3;
		}

		static readonly float[] Across = { 0.1f, 0.3f, 0.5f, 0.7f, 0.9f };

		// Just before the slice, on the cabin's own surface
		static Vector3 ColourAtEdge(Segment line, Picture picture)
		{
			Vector3 colour = Vector3.zero;
			foreach (float beside in Across) foreach (float back in new[] { 0.002f, 0.015f, 0.03f }) colour += picture.At(line.UV0 + (line.UV1 - line.UV0) * beside + line.UVInwards * Math.Min(back, line.Reach)) * (1f / Across.Length / 3);
			return colour;
		}

		static Segment NearestFacing(List<Segment> outline, Vector3 at, Vector3 inwards)
		{
			Segment best = null;
			float least = float.MaxValue;
			foreach (Segment s in outline)
			{
				if (s.Look < 0) continue;
				float distance = s.DistanceTo(at.x, at.y) + (s.FaceX * inwards.x + s.FaceY * inwards.y < 0.05f ? 0.05f : 0);
				if (distance < least) { least = distance; best = s; }
			}
			return best;
		}

		// A panel that starts at a cabin's edge (p) and runs on to q in that cabin's own pattern
		void AddSlant(Segment line, Vector3 p0, Vector3 p1, Vector3 q0, Vector3 q1, Vector3 normal, Vector3 light0, Vector3 light1)
		{
			List<int> triangles = TrianglesFor(line == null ? -1 : line.Look);
			float length = Math.Max((q0 - p0).magnitude, (q1 - p1).magnitude), from = 0, back = 0, reach = 0, t0 = 0, t1 = 0;
			if (length < 1e-5f) return;
			bool repeats = line != null && line.Repeats && line.Onwards <= 0.02f;
			if (line != null)
			{
				back = line.Back;
				reach = line.Reach;
				t0 = Along(line, p0.x, p0.y);
				t1 = Along(line, p1.x, p1.y);
			}
			for (int guard = 0; from < length - 1e-4f && guard < 200; ++guard)
			{
				float to = length;
				if (repeats && reach >= 0.01f) to = Math.Min(length, ((float)Math.Floor((back + from) / reach + 0.001f) + 1) * reach - back);
				int first = Points.Count;
				for (int i = 0; i < 4; ++i)
				{
					float at = i < 2 ? from : to;
					Vector3 p = i % 2 == 0 ? p0 : p1, q = i % 2 == 0 ? q0 : q1;
					Points.Add(p + (q - p) * (at / length));
					Normals.Add(i % 2 == 0 ? light0 : light1);
					UV.Add(line == null ? Vector2.zero : line.PanelAt(i % 2 == 0 ? t0 : t1, at / length, length));
					Light.Add(line == null ? Vector2.zero : line.LightAt(i % 2 == 0 ? t0 : t1));
				}
				Quad(Points, triangles, first, normal);
				from = to;
			}
		}

		void AddBand(Segment line, Vector3 a, Vector3 b, Vector3 inwards, float towardsCabin)
		{
			if (line == null) return;
			const float Wide = 0.035f, Behind = 0.0015f; // a bit wider than what gets cut away
			Vector3 outwards = new Vector3(inwards.x, inwards.y, 0).normalized * -1, back = new Vector3(0, 0, -towardsCabin * Behind);
			int first = Points.Count;
			for (int i = 0; i < 4; ++i)
			{
				float t = Along(line, i % 2 == 0 ? a.x : b.x, i % 2 == 0 ? a.y : b.y);
				Points.Add((i % 2 == 0 ? a : b) + outwards * (i < 2 ? 0 : Wide) + back);
				Normals.Add(new Vector3(0, 0, towardsCabin));
				UV.Add(line.UV0 + (line.UV1 - line.UV0) * t);
				Light.Add(line.LightAt(t));
			}
			Quad(Points, TrianglesFor(line.Look), first, new Vector3(0, 0, towardsCabin));

			// and a sliver right under the seam, for single pixels that show through
			const float Under = 0.0012f, Reaches = 0.007f;
			first = Points.Count;
			for (int i = 0; i < 4; ++i)
			{
				float t = Along(line, i % 2 == 0 ? a.x : b.x, i % 2 == 0 ? a.y : b.y);
				Points.Add((i % 2 == 0 ? a : b) + outwards * Under + new Vector3(0, 0, i < 2 ? Reaches : -Reaches));
				Normals.Add(outwards * -1);
				UV.Add(line.UV0 + (line.UV1 - line.UV0) * t);
				Light.Add(line.LightAt(t));
			}
			Quad(Points, TrianglesFor(line.Look), first, outwards * -1);
		}

		void AddSolid(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing)
		{
			int corner = SolidPoints.Count;
			SolidPoints.Add(a);
			SolidPoints.Add(b);
			SolidPoints.Add(c);
			SolidPoints.Add(d);
			Quad(SolidPoints, SolidTriangles, corner, facing);
		}

		// Carries a piece of floor on to the wall, just behind the cabin's own
		static float Length(Segment s) { return (float)Math.Sqrt((s.X1 - s.X0) * (s.X1 - s.X0) + (s.Y1 - s.Y0) * (s.Y1 - s.Y0)); }

		void AddSill(Segment line, float from, float to, EndView view)
		{
			const float Behind = 0.0015f;
			int first = Points.Count;
			for (int i = 0; i < 4; ++i)
			{
				float t = i % 2 == 0 ? from : to;
				Points.Add(new Vector3(line.X0 + (line.X1 - line.X0) * t - line.FaceX * Behind, line.Y0 + (line.Y1 - line.Y0) * t - line.FaceY * Behind, (i < 2 ? view.SliceDepth - 0.02f : view.WallDepth + 0.03f) * view.Outward));
				Normals.Add(new Vector3(line.FaceX, line.FaceY, 0));
				UV.Add(line.UV0 + (line.UV1 - line.UV0) * t);
				Light.Add(line.LightAt(t));
			}
			Quad(Points, TrianglesFor(line.Look), first, new Vector3(line.FaceX, line.FaceY, 0));
		}

		public const int FrameLook = -2; // a plain dark trim instead of something copied

		List<Vector2> mouthShape; // the shape inside the frame, if there is one
		float mouthDepth, mouthFront;

		// Puts the real end of a chamber back, further out, and widens the frame to where that leaves off
		void AddEnd(EndPiece end, List<Vector2> frame, float stop, float front, float outward)
		{
			foreach (KeyValuePair<int, List<int>> part in end.Triangles)
			{
				List<int> triangles = TrianglesFor(part.Key);
				foreach (int i in part.Value) triangles.Add(Points.Count + i);
			}
			foreach (Vector3 p in end.Points) Points.Add(new Vector3(p.x, p.y, p.z + end.Shift));
			Normals.AddRange(end.Normals);
			UV.AddRange(end.UV);
			Light.AddRange(end.Light);

			Vector2 middle = Vector2.zero;
			foreach (Vector2 p in frame) middle += p * (1f / frame.Count);
			List<float> angles = new List<float>();
			foreach (List<Vector2> loop in new[] { frame, end.Mouth }) foreach (Vector2 p in loop) angles.Add((float)Math.Atan2(p.y - middle.y, p.x - middle.x));
			angles.Sort();
			Vector3 facing = new Vector3(0, 0, outward);
			for (int i = 0; i < angles.Count; ++i)
			{
				float one = angles[i], two = i + 1 < angles.Count ? angles[i + 1] : angles[0] + (float)(2 * Math.PI);
				if (two - one < 1e-4f) continue;
				Vector2 a = Reach(end.Mouth, middle, one, frame), b = Reach(end.Mouth, middle, two, frame), c = Reach(frame, middle, one, null), d = Reach(frame, middle, two, null);
				if ((a - c).magnitude + (b - d).magnitude < 0.002f) continue;
				FrameQuad(a, b, c, d, front, front, facing);
			}
			for (int i = 0; i < end.Mouth.Count; ++i)
			{
				Vector2 a = end.Mouth[i], b = end.Mouth[(i + 1) % end.Mouth.Count], along = (b - a).normalized, inwards = new Vector2(-along.y, along.x);
				if ((middle.x - a.x) * inwards.x + (middle.y - a.y) * inwards.y < 0) inwards = inwards * -1;
				FrameQuad(a, b, a, b, front, stop - outward * 0.004f, new Vector3(inwards.x, inwards.y, 0));
			}
		}

		// How far a shape goes in a direction, but no further than another one
		static Vector2 Reach(List<Vector2> loop, Vector2 from, float angle, List<Vector2> limit)
		{
			Vector2 way = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));
			float far = Far(loop, from, way);
			if (limit != null) far = Math.Min(far, Far(limit, from, way));
			return from + way * far;
		}

		static float Far(List<Vector2> loop, Vector2 from, Vector2 way)
		{
			float far = 0;
			for (int i = 0; i < loop.Count; ++i)
			{
				Vector2 a = loop[i] - from, along = loop[(i + 1) % loop.Count] - loop[i];
				float cross = way.x * along.y - way.y * along.x;
				if (Math.Abs(cross) < 1e-9f) continue;
				float distance = (a.x * along.y - a.y * along.x) / cross, on = (a.x * way.y - a.y * way.x) / cross;
				if (distance > far && on > -1e-3f && on < 1.001f) far = distance;
			}
			return far;
		}

		// Where a passage opens into a bigger cabin, its mouth gets a trim, like the hatch that was there had
		void AddFrame(Opening opening, EndView view, int side)
		{
			const float Wide = 0.045f, Thick = 0.018f, Close = 0.004f;
			List<Vector2[]> pieces = new List<Vector2[]>();
			int mouth = 0;
			foreach (Opening.Edge edge in opening.Edges)
			{
				if (!(side == 0 ? edge.SolidA : edge.SolidB)) ++mouth;
				if (Math.Abs(edge.X1 - edge.X0) + Math.Abs(edge.Y1 - edge.Y0) > 1e-4f) pieces.Add(new[] { new Vector2(edge.X0, edge.Y0), new Vector2(edge.X1, edge.Y1) });
			}
			if (mouth < 3 || pieces.Count < 3) return; // this cabin just ends here

			// put the edges in order, all the way around
			List<Vector2> loop = new List<Vector2> { pieces[0][0], pieces[0][1] };
			pieces.RemoveAt(0);
			while (pieces.Count > 0)
			{
				Vector2 end = loop[loop.Count - 1];
				int best = -1;
				bool flip = false;
				float nearest = Close * Close * 9;
				for (int i = 0; i < pieces.Count; ++i)
				{
					float d0 = (pieces[i][0] - end).sqrMagnitude, d1 = (pieces[i][1] - end).sqrMagnitude;
					if (Math.Min(d0, d1) >= nearest) continue;
					nearest = Math.Min(d0, d1);
					best = i;
					flip = d1 < d0;
				}
				if (best < 0) break;
				loop.Add(pieces[best][flip ? 0 : 1]);
				pieces.RemoveAt(best);
			}
			if ((loop[0] - loop[loop.Count - 1]).magnitude > 0.03f) return; // not a closed shape
			loop.RemoveAt(loop.Count - 1);
			// small notches, from a lamp or a trim, don't belong in a frame
			List<Vector2> plain = Slicer.Hull(new List<Vector2>(loop));
			if (AreaOf(plain) < Math.Abs(AreaOf(loop)) * 1.12f) loop = plain;
			for (bool any = true; any && loop.Count > 4;)
			{
				any = false;
				int flattest = -1;
				float least = 0.008f;
				for (int i = 0; i < loop.Count; ++i)
				{
					Vector2 before = loop[(i + loop.Count - 1) % loop.Count], after = loop[(i + 1) % loop.Count];
					float off = Segment.Distance(loop[i].x, loop[i].y, before.x, before.y, after.x, after.y);
					if (off < least) { least = off; flattest = i; }
				}
				if (flattest < 0) break;
				loop.RemoveAt(flattest);
				any = true;
			}
			if (AreaOf(loop) < 0) loop.Reverse(); // anticlockwise

			List<Vector2> outer = new List<Vector2>(), inner = new List<Vector2>();
			float depth = float.MaxValue;
			for (int i = 0; i < loop.Count; ++i)
			{
				Vector2 before = (loop[i] - loop[(i + loop.Count - 1) % loop.Count]).normalized, after = (loop[(i + 1) % loop.Count] - loop[i]).normalized;
				Vector2 n0 = new Vector2(before.y, -before.x), n1 = new Vector2(after.y, -after.x), away = (n0 + n1).normalized;
				float stretch = Math.Max(0.5f, away.x * n0.x + away.y * n0.y);
				outer.Add(loop[i] + away * (Wide / stretch));
				inner.Add(loop[i] + away * (0.002f / stretch)); // not in the same plane as the passage itself
				for (int k = 0; k < 5; ++k) depth = Math.Min(depth, view.WallDepthAt(loop[i].x + away.x * Wide * k * 0.4f, loop[i].y + away.y * Wide * k * 0.4f));
			}
			mouthShape = inner;
			mouthDepth = depth;
			mouthFront = (depth - Thick) * view.Outward;
			float front = (depth - Thick) * view.Outward, back = (view.WallDepth + 0.06f) * view.Outward;
			for (int i = 0; i < loop.Count; ++i)
			{
				int j = (i + 1) % loop.Count;
				Vector2 along = (loop[j] - loop[i]).normalized, inwards = new Vector2(-along.y, along.x);
				FrameQuad(inner[i], inner[j], outer[i], outer[j], front, front, new Vector3(0, 0, -view.Outward));
				FrameQuad(inner[i], inner[j], inner[i], inner[j], front, (depth + 0.006f) * view.Outward, new Vector3(inwards.x, inwards.y, 0));
				FrameQuad(outer[i], outer[j], outer[i], outer[j], front, back, new Vector3(-inwards.x, -inwards.y, 0));
			}
		}

		static float AreaOf(List<Vector2> loop)
		{
			float area = 0;
			for (int i = 0; i < loop.Count; ++i) { Vector2 p = loop[i], q = loop[(i + 1) % loop.Count]; area += p.x * q.y - q.x * p.y; }
			return area * 0.5f;
		}

		void FrameQuad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float near, float far, Vector3 facing)
		{
			int first = Points.Count;
			Points.Add(new Vector3(a.x, a.y, near));
			Points.Add(new Vector3(b.x, b.y, near));
			Points.Add(new Vector3(c.x, c.y, far));
			Points.Add(new Vector3(d.x, d.y, far));
			for (int i = 0; i < 4; ++i) { Normals.Add(facing); UV.Add(Vector2.zero); Light.Add(Vector2.zero); }
			Quad(Points, TrianglesFor(FrameLook), first, facing);
		}

		internal List<int> TrianglesFor(int look)
		{
			List<int> triangles;
			if (!Triangles.TryGetValue(look, out triangles)) Triangles.Add(look, triangles = new List<int>());
			return triangles;
		}

		static void AddUpToWall(Lining[] linings, EndView[] views, List<Segment>[] outlines, Opening.Edge edge, int owner, Segment line, EndPiece endPiece)
		{
			EndView other = views[1 - owner];
			float dx = edge.X1 - edge.X0, dy = edge.Y1 - edge.Y0, length = (float)Math.Sqrt(dx * dx + dy * dy);
			int parts = Math.Max(1, (int)Math.Ceiling(length / 0.25f));
			for (int i = 0; i < parts; ++i)
			{
				Opening.Edge part = edge;
				part.X0 = edge.X0 + dx * i / parts; part.Y0 = edge.Y0 + dy * i / parts;
				part.X1 = edge.X0 + dx * (i + 1) / parts; part.Y1 = edge.Y0 + dy * (i + 1) / parts;
				// go by the nearest bit of wall, so there's never a gap
				float depth = 0;
				for (int n = 0; n < 15; ++n)
				{
					float along = (n % 5) * 0.25f, away = 0.01f + (n / 5) * 0.02f;
					depth = Math.Min(depth, other.WallDepthAt(part.X0 + (part.X1 - part.X0) * along - part.FaceX * away, part.Y0 + (part.Y1 - part.Y0) * along - part.FaceY * away));
				}
				if (endPiece == null) { AddStrip(linings, views, outlines, part, owner, line, depth * other.Outward); continue; }
				// Out to the middle and back again: that way the pattern arrives at the end piece just like it left the cabin
				float start = views[owner].SliceDepth * views[owner].Outward, middle = start + endPiece.Shift / 2;
				AddStrip(linings, outlines, part, owner, line, start, middle);
				AddStrip(linings, outlines, part, owner, line, start + endPiece.Shift, middle);
				linings[owner].AddSolid(part, start - views[owner].Outward * SolidOverlap, depth * other.Outward);
				linings[owner].AddBehind(part, line, start + endPiece.Shift, endPiece.Depth * views[owner].Outward + endPiece.Shift);
			}
		}

		static void AddStrip(Lining[] linings, EndView[] views, List<Segment>[] outlines, Opening.Edge edge, int owner, Segment line, float end) { AddStrip(linings, views, outlines, edge, owner, line, end, end, 0.03f); }

		// From where the owner's cabin was sliced to the given places along the joint, one for each end of the edge
		static void AddStrip(Lining[] linings, EndView[] views, List<Segment>[] outlines, Opening.Edge edge, int owner, Segment line, float end, float end1, float backing)
		{
			float start = views[owner].SliceDepth * views[owner].Outward;
			AddStrips(linings, outlines, edge, owner, line, start, end, end1);
			Lining lining = linings[line == null ? owner : line.Side];
			if (edge.SolidA != edge.SolidB)
			{
				float t0 = 0, t1 = 0;
				if (line == null || line.Look < 0) line = Nearest(outlines, owner, (edge.X0 + edge.X1) * 0.5f, (edge.Y0 + edge.Y1) * 0.5f) ?? line;
				if (line != null) { lining = linings[line.Side]; t0 = Along(line, edge.X0, edge.Y0); t1 = Along(line, edge.X1, edge.Y1); }
				AddBacking(lining, lining.TrianglesFor(line == null ? -1 : line.Look), edge, end + views[1 - owner].Outward * 0.003f, end1 + views[1 - owner].Outward * 0.003f, backing, -views[1 - owner].Outward, line == null ? Vector2.zero : line.TextureAt(t0, line.Back), line == null ? Vector2.zero : line.TextureAt(t1, line.Back), line, t0, t1);
			}
			lining.AddSolid(edge, start - views[owner].Outward * SolidOverlap, Math.Abs(end - start) > Math.Abs(end1 - start) ? end : end1);
		}

		static void AddStrip(Lining[] linings, List<Segment>[] outlines, Opening.Edge edge, int owner, Segment line, float start, float end) { AddStrips(linings, outlines, edge, owner, line, start, end, end); }

		static void AddStrips(Lining[] linings, List<Segment>[] outlines, Opening.Edge edge, int owner, Segment line, float start, float end, float end1)
		{
			// the last piece ends at a slant if need be
			float length0 = Math.Abs(end - start), length1 = Math.Abs(end1 - start), length = Math.Max(length0, length1), shorter = Math.Min(length0, length1);
			if (line == null || line.Look < 0) line = Nearest(outlines, owner, (edge.X0 + edge.X1) * 0.5f, (edge.Y0 + edge.Y1) * 0.5f) ?? line;

			// Pieces meet exactly. Overlapping them would make bright lines, since lamps light such spots twice.
			float dx = edge.X1 - edge.X0, dy = edge.Y1 - edge.Y0, size = (float)Math.Sqrt(dx * dx + dy * dy);

			Vector3 facing = new Vector3(edge.FaceX, edge.FaceY, 0), n0 = edge.IsSpeck ? new Vector3(edge.LitX, edge.LitY, 0) : facing, n1 = n0;
			float t0 = 0, t1 = 0, back = 0, reach = 0, stretch = 1;
			bool repeats = line != null && line.Repeats;
			if (line != null)
			{
				t0 = Along(line, edge.X0, edge.Y0);
				t1 = Along(line, edge.X1, edge.Y1);
				back = line.Back;
				reach = line.Reach;
				if (!repeats && length > reach) stretch = 0.999f * reach / length;
				if (line.FaceX * (edge.IsSpeck ? edge.LitX : edge.FaceX) + line.FaceY * (edge.IsSpeck ? edge.LitY : edge.FaceY) > 0.7f)
				{
					n0 = (line.Normal0 + (line.Normal1 - line.Normal0) * t0).normalized;
					n1 = (line.Normal0 + (line.Normal1 - line.Normal0) * t1).normalized;
				}
			}
			Lining lining = linings[line == null ? owner : line.Side];
			List<int> triangles = lining.TrianglesFor(line == null ? -1 : line.Look);

			// a new piece each time the texture turns around
			float direction = (length0 > length1 ? end : end1) < start ? -1 : 1, from = 0;
			for (int guard = 0; from < length - 1e-4f && guard < 200; ++guard)
			{
				float to = length;
				if (repeats && reach >= 0.01f) to = Math.Min(length, ((float)Math.Floor((back + from) / reach + 0.001f) + 1) * reach - back);
				if (to > shorter) to = length;
				int first = lining.Points.Count;
				for (int i = 0; i < 4; ++i)
				{
					float at = i < 2 ? from : to < length ? to : i == 2 ? length0 : length1, place = start + direction * at;
					lining.Points.Add(new Vector3(i % 2 == 0 ? edge.X0 : edge.X1, i % 2 == 0 ? edge.Y0 : edge.Y1, place));
					lining.Normals.Add(i % 2 == 0 ? n0 : n1);
					lining.UV.Add(line == null ? Vector2.zero : line.TextureAt(i % 2 == 0 ? t0 : t1, back + at * stretch));
					lining.Light.Add(line == null ? Vector2.zero : line.LightAt(i % 2 == 0 ? t0 : t1));
				}
				Quad(lining.Points, triangles, first, facing);
				from = to;
			}

			Vector2 near0 = line == null ? Vector2.zero : line.TextureAt(t0, back), near1 = line == null ? Vector2.zero : line.TextureAt(t1, back);
			if (size > 1e-6f)
			{
				// a sliver just behind each seam, in case a single pixel shows through
				const float Wide = 0.006f, Behind = 0.0012f;
				dx *= Wide / size;
				dy *= Wide / size;
				for (int end0 = 0; end0 < 2; ++end0)
				{
					float x = (end0 == 0 ? edge.X0 : edge.X1) - edge.FaceX * Behind, y = (end0 == 0 ? edge.Y0 : edge.Y1) - edge.FaceY * Behind;
					int seam = lining.Points.Count;
					for (int i = 0; i < 4; ++i)
					{
						// barely past the seam, or it would stick out around corners
						float across = i % 2 == 0 ? (end0 == 0 ? -0.15f : -1) : (end0 == 0 ? 1 : 0.15f);
						lining.Points.Add(new Vector3(x + dx * across, y + dy * across, i < 2 ? start : end0 == 0 ? end : end1));
						lining.Normals.Add(end0 == 0 ? n0 : n1);
						lining.UV.Add(line == null ? Vector2.zero : line.TextureAt(end0 == 0 ? t0 : t1, back));
						lining.Light.Add(line == null ? Vector2.zero : line.LightAt(end0 == 0 ? t0 : t1));
					}
					Quad(lining.Points, triangles, seam, facing);
				}
				// and across both ends, where it meets the cabins' own surfaces
				for (int far = 0; far < 2; ++far)
				{
					int seam = lining.Points.Count;
					for (int i = 0; i < 4; ++i)
					{
						float z = far == 0 ? start : i % 2 == 0 ? end : end1;
						lining.Points.Add(new Vector3((i % 2 == 0 ? edge.X0 : edge.X1) - edge.FaceX * Behind, (i % 2 == 0 ? edge.Y0 : edge.Y1) - edge.FaceY * Behind, z + (i < 2 ? -Wide : Wide)));
						lining.Normals.Add(i % 2 == 0 ? n0 : n1);
						lining.UV.Add(line == null ? Vector2.zero : line.TextureAt(i % 2 == 0 ? t0 : t1, back));
						lining.Light.Add(line == null ? Vector2.zero : line.LightAt(i % 2 == 0 ? t0 : t1));
					}
					Quad(lining.Points, triangles, seam, facing);
				}
			}
			AddBacking(lining, triangles, edge, start, start, 0.03f, -direction, near0, near1, line, t0, t1);
		}

		// Just behind the end piece, in case the model has hairline cracks between its parts
		void AddBehind(Opening.Edge edge, Segment line, float from, float to)
		{
			if (line == null || line.Look < 0) return;
			const float Behind = 0.003f;
			int first = Points.Count;
			for (int i = 0; i < 4; ++i)
			{
				float x = i % 2 == 0 ? edge.X0 : edge.X1, y = i % 2 == 0 ? edge.Y0 : edge.Y1;
				Points.Add(new Vector3(x - edge.FaceX * Behind, y - edge.FaceY * Behind, i < 2 ? from : to));
				Normals.Add(new Vector3(edge.FaceX, edge.FaceY, 0));
				UV.Add(line.TextureAt(Along(line, x, y), line.Back));
				Light.Add(line.LightAt(Along(line, x, y)));
			}
			Quad(Points, TrianglesFor(line.Look), first, new Vector3(edge.FaceX, edge.FaceY, 0));
		}

		void AddSolid(Opening.Edge edge, float from, float to)
		{
			int corner = SolidPoints.Count;
			SolidPoints.Add(new Vector3(edge.X0, edge.Y0, from));
			SolidPoints.Add(new Vector3(edge.X1, edge.Y1, from));
			SolidPoints.Add(new Vector3(edge.X0, edge.Y0, to));
			SolidPoints.Add(new Vector3(edge.X1, edge.Y1, to));
			Quad(SolidPoints, SolidTriangles, corner, new Vector3(edge.FaceX, edge.FaceY, 0));
		}

		// Closes off the back of something, as seen from the other cabin
		public void AddBack(Back back, float outward)
		{
			int first = Points.Count, count = back.Shape.Count;
			Vector2 middle = Vector2.zero;
			foreach (Vector2 corner in back.Shape) middle += corner * (1f / count);
			for (int i = 0; i <= count; ++i)
			{
				Vector2 p = i < count ? back.Shape[i] : middle;
				Points.Add(new Vector3(p.x, p.y, (back.Depth + 0.002f) * outward));
				Normals.Add(new Vector3(0, 0, outward));
				UV.Add(back.UV);
				Light.Add(back.Light);
			}
			List<int> triangles = TrianglesFor(back.Look);
			for (int i = 0; i < count; ++i)
			{
				int a = first + i, b = first + (i + 1) % count, c = first + count;
				bool forwards = Vector3.Cross(Points[b] - Points[a], Points[c] - Points[a]).z * outward > 0;
				triangles.AddRange(forwards ? new[] { a, b, c } : new[] { a, c, b });
			}
		}

		// A narrow band behind the cabin's surface. It only shows if there's a hairline crack where the two meet.
		static void AddBacking(Lining lining, List<int> triangles, Opening.Edge edge, float z0, float z1, float width, float facing, Vector2 uv0, Vector2 uv1, Segment line, float t0, float t1)
		{
			Vector3 normal = new Vector3(0, 0, facing);
			int first = lining.Points.Count;
			for (int i = 0; i < 4; ++i)
			{
				float away = i < 2 ? 0 : width;
				lining.Points.Add(new Vector3((i % 2 == 0 ? edge.X0 : edge.X1) - edge.FaceX * away, (i % 2 == 0 ? edge.Y0 : edge.Y1) - edge.FaceY * away, i % 2 == 0 ? z0 : z1));
				lining.Normals.Add(normal);
				lining.UV.Add(i % 2 == 0 ? uv0 : uv1);
				lining.Light.Add(line == null ? Vector2.zero : line.LightAt(i % 2 == 0 ? t0 : t1));
			}
			Quad(lining.Points, triangles, first, normal);
		}

		internal static void Quad(List<Vector3> points, List<int> triangles, int first, Vector3 facing)
		{
			bool forwards = Vector3.Dot(Vector3.Cross(points[first + 1] - points[first], points[first + 2] - points[first]), facing) > 0;
			int b = first + (forwards ? 1 : 2), c = first + (forwards ? 2 : 1);
			triangles.AddRange(new[] { first, b, c, c, b, first + 3 });
		}

		static float Along(Segment line, float x, float y)
		{
			float dx = line.X1 - line.X0, dy = line.Y1 - line.Y0, length = dx * dx + dy * dy;
			return length < 1e-12f ? 0 : Math.Max(0, Math.Min(1, ((x - line.X0) * dx + (y - line.Y0) * dy) / length));
		}

		static Segment Nearest(List<Segment>[] outlines, int owner, float x, float y)
		{
			Segment best = null;
			float bestDistance = float.MaxValue;
			for (int n = 0; n < 2 && best == null; ++n)
			{
				foreach (Segment s in outlines[n == 0 ? owner : 1 - owner])
				{
					if (s.Look < 0) continue;
					float distance = s.DistanceTo(x, y);
					if (distance < bestDistance) { bestDistance = distance; best = s; }
				}
			}
			return best;
		}
	}
}
