// The geometry behind removing walls: finds the end wall of an interior, and cuts things out of a mesh.
// Everything here is in "joint space": the origin is halfway between the two hatches and Z runs along the joint.
// Nothing in this file depends on KSP, so it can be tested outside the game.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA
{
	// A square grid of cells facing the joint
	static class Grid
	{
		public const int Size = 140;
		public const float Cell = 0.04f;
		public const float Half = Size * Cell * 0.5f;

		public static float Center(int i) { return (i + 0.5f) * Cell - Half; }
		public static int Index(float v) { return (int)Math.Floor((v + Half) / Cell); }
		public static bool Inside(int x, int y) { return x >= 0 && y >= 0 && x < Size && y < Size; }

		public static float Sample(float[] values, float x, float y)
		{
			float gx = (x + Half) / Cell - 0.5f, gy = (y + Half) / Cell - 0.5f;
			int ix = Math.Max(0, Math.Min(Size - 2, (int)Math.Floor(gx))), iy = Math.Max(0, Math.Min(Size - 2, (int)Math.Floor(gy)));
			float fx = Math.Max(0, Math.Min(1, gx - ix)), fy = Math.Max(0, Math.Min(1, gy - iy));
			int i = iy * Size + ix;
			float low = values[i] + (values[i + 1] - values[i]) * fx;
			float high = values[i + Size] + (values[i + Size + 1] - values[i + Size]) * fx;
			return low + (high - low) * fy;
		}
	}

	// What one interior looks like from the joint: every surface behind each grid cell.
	// Depth is measured outwards, so the cabin has negative depth and the joint is at 0.
	class EndView
	{
		struct Hit
		{
			public float Depth, SlopeX, SlopeY; // slopes say how the depth changes across the surface
			public bool FacesCabin, IsProp;
		}

		// These are measured from the hatch, which sits in the wall
		const float DeepestLook = -1.2f;
		const float FurthestOut = 0.4f;
		const float WallZone = 0.25f; // steps, trim and panels this close to the wall count as part of it

		readonly float hatchDepth;
		readonly float outward; // +1 if this interior's outward direction is +Z, otherwise -1
		readonly List<Vector3> otherHatches = new List<Vector3>();
		readonly bool[] hatch = new bool[Grid.Size * Grid.Size];
		List<Hit>[] cells = new List<Hit>[Grid.Size * Grid.Size];
		List<Vector3> surfaces = new List<Vector3>(); // corners of everything in the cabin itself that faces inwards, three at a time
		Hit[] wall = new Hit[Grid.Size * Grid.Size];
		bool[] hasWall = new bool[Grid.Size * Grid.Size];

		public float WallDepth { get; private set; }

		// Where the end of the cabin gets sliced off: just inside the wall and everything that belongs to it
		public float SliceDepth { get; private set; }

		public EndView(float outward, float hatchDepth)
		{
			this.outward = outward;
			this.hatchDepth = hatchDepth;
		}

		public float Outward { get { return outward; } }
		public float DeepestVisible { get { return hatchDepth + DeepestLook; } }

		public void AddOtherHatch(Vector3 position) { otherHatches.Add(position); }

		public float HatchArea
		{
			get
			{
				int count = 0;
				foreach (bool covered in hatch) if (covered) ++count;
				return count * Grid.Cell * Grid.Cell;
			}
		}

		public void AddHatch(IList<Vector3> points, IList<int> triangles) { Scan(points, triangles, false, true); }
		public void Add(IList<Vector3> points, IList<int> triangles, bool isProp) { Scan(points, triangles, isProp, false); }

		void Scan(IList<Vector3> points, IList<int> triangles, bool isProp, bool isHatch)
		{
			float deepest = hatchDepth + DeepestLook, furthest = hatchDepth + FurthestOut;
			for (int t = 0; t + 2 < triangles.Count; t += 3)
			{
				Vector3 a = points[triangles[t]], b = points[triangles[t + 1]], c = points[triangles[t + 2]];
				float da = a.z * outward, db = b.z * outward, dc = c.z * outward;
				if (Math.Max(da, Math.Max(db, dc)) < deepest || Math.Min(da, Math.Min(db, dc)) > furthest) continue;

				float area = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
				if (Math.Abs(area) < 1e-9f) continue; // edge-on

				if (!isHatch && !isProp && area * outward < 0) { surfaces.Add(a); surfaces.Add(b); surfaces.Add(c); }
				float slopeX = ((db - da) * (c.y - a.y) - (dc - da) * (b.y - a.y)) / area, slopeY = ((dc - da) * (b.x - a.x) - (db - da) * (c.x - a.x)) / area;
				int x0 = Math.Max(0, Grid.Index(Math.Min(a.x, Math.Min(b.x, c.x)))), x1 = Math.Min(Grid.Size - 1, Grid.Index(Math.Max(a.x, Math.Max(b.x, c.x))));
				int y0 = Math.Max(0, Grid.Index(Math.Min(a.y, Math.Min(b.y, c.y)))), y1 = Math.Min(Grid.Size - 1, Grid.Index(Math.Max(a.y, Math.Max(b.y, c.y))));
				for (int y = y0; y <= y1; ++y)
				{
					float py = Grid.Center(y);
					for (int x = x0; x <= x1; ++x)
					{
						float px = Grid.Center(x);
						float u = ((px - a.x) * (c.y - a.y) - (py - a.y) * (c.x - a.x)) / area;
						float v = ((b.x - a.x) * (py - a.y) - (b.y - a.y) * (px - a.x)) / area;
						if (u < -1e-4f || v < -1e-4f || u + v > 1.0001f) continue;

						float depth = da + (db - da) * u + (dc - da) * v;
						if (depth < deepest || depth > furthest) continue;

						int cell = y * Grid.Size + x;
						if (isHatch) { hatch[cell] = true; continue; }
						if (cells[cell] == null) cells[cell] = new List<Hit>();
						cells[cell].Add(new Hit { Depth = depth, FacesCabin = area * outward < 0, IsProp = isProp, SlopeX = slopeX, SlopeY = slopeY });
					}
				}
			}
		}

		public bool FindWall()
		{
			// The wall's depth is the most common one among the outermost surfaces near the hatch
			int[] histogram = new int[160];
			for (int i = 0; i < cells.Length; ++i)
			{
				if (cells[i] == null) continue;
				foreach (Hit hit in cells[i])
				{
					if (!hit.IsProp && hit.FacesCabin && (!hasWall[i] || hit.Depth > wall[i].Depth))
					{
						hasWall[i] = true;
						wall[i] = hit;
					}
				}
				float x = Grid.Center(i % Grid.Size), y = Grid.Center(i / Grid.Size);
				if (hasWall[i] && x * x + y * y < 0.8f * 0.8f) ++histogram[Bucket(wall[i].Depth)];
			}

			// neighbouring buckets count together, so a wall that falls between two still wins
			int best = -1, most = 0;
			for (int i = 1; i < histogram.Length - 1; ++i)
			{
				int count = histogram[i - 1] + histogram[i] + histogram[i + 1];
				if (count > most) { most = count; best = i; }
			}
			if (most < 40) return false; // no wall here, or barely any

			float total = 0;
			int found = 0;
			for (int i = 0; i < cells.Length; ++i)
			{
				if (hasWall[i] && Math.Abs(Bucket(wall[i].Depth) - best) <= 1) { total += wall[i].Depth; ++found; }
			}
			WallDepth = total / found;
			LookAroundHatch();
			FindSlice();
			return true;
		}

		// Some hatches are at the end of a small chamber, such as an airlock. What fills most of the view is then the front of
		// that chamber, well inside the cabin. The wall that matters is the one right around the hatch.
		public bool IsChamber { get; private set; }

		void LookAroundHatch()
		{
			const int Ring = 3; // cells
			const float FurtherOut = 0.3f;
			List<float> depths = new List<float>();
			for (int y = Ring; y < Grid.Size - Ring; ++y)
			{
				for (int x = Ring; x < Grid.Size - Ring; ++x)
				{
					int i = y * Grid.Size + x;
					if (hatch[i] || !hasWall[i]) continue;
					bool isBeside = false;
					for (int dy = -Ring; dy <= Ring && !isBeside; ++dy) for (int dx = -Ring; dx <= Ring && !isBeside; ++dx) isBeside = hatch[i + dy * Grid.Size + dx];
					if (isBeside) depths.Add(wall[i].Depth);
				}
			}
			if (depths.Count < 30) return;
			depths.Sort();
			float around = depths[depths.Count / 2];
			if (around < WallDepth + FurtherOut) return;
			WallDepth = around;
			IsChamber = true;
		}

		static readonly float bucketSize = (FurthestOut - DeepestLook) / 160;
		int Bucket(float depth) { return Math.Max(0, Math.Min(159, (int)((depth - hatchDepth - DeepestLook) / bucketSize))); }

		// Steps in the wall and trim on it all go, so slice behind the deepest of them. Only surfaces facing
		// down the cabin count: those are the ones that would be left standing.
		void FindSlice()
		{
			int[] histogram = new int[160];
			foreach (List<Hit> hits in cells)
			{
				if (hits == null) continue;
				foreach (Hit hit in hits)
				{
					bool flat = hit.SlopeX * hit.SlopeX + hit.SlopeY * hit.SlopeY < 0.35f * 0.35f;
					if (!hit.IsProp && hit.FacesCabin && flat && hit.Depth <= WallDepth && hit.Depth > WallDepth - WallZone) ++histogram[Bucket(hit.Depth)];
				}
			}
			SliceDepth = WallDepth;
			for (int i = 0; i < histogram.Length; ++i)
			{
				if (histogram[i] < 6) continue;
				SliceDepth = Math.Min(WallDepth, hatchDepth + DeepestLook + i * bucketSize);
				break;
			}
			SliceDepth -= 0.015f;
		}

		public void SliceAt(float depth) { SliceDepth = depth; stepBack = 0; }

		// Further in than the wall needs, to have more room for a slope. What's on the wall still goes by where the wall starts.
		public void StepBack(float by) { SliceDepth -= by - stepBack; stepBack = by; }
		public float WallStart { get { return SliceDepth + stepBack; } }
		float stepBack;

		// Whether slicing here would leave part of the wall, a step or a trim, standing in the way through
		public bool LeavesStanding(float depth, Opening way)
		{
			const int Few = 6; // cells
			const float Beside = 0.02f;
			int standing = 0;
			for (int i = 0; i < cells.Length; ++i)
			{
				if (cells[i] == null) continue;
				foreach (Hit hit in cells[i])
				{
					bool flat = hit.SlopeX * hit.SlopeX + hit.SlopeY * hit.SlopeY < 0.35f * 0.35f;
					if (hit.IsProp || !hit.FacesCabin || !flat || hit.Depth >= depth || hit.Depth < SliceDepth) continue;
					if (way.DistanceAt(Grid.Center(i % Grid.Size), Grid.Center(i / Grid.Size)) < -Beside && ++standing >= Few) return true;
				}
			}
			return false;
		}

		// Whether the hatch was here, or right next to here
		// For testing: how far the hatch reaches
		public string HatchExtent()
		{
			int x0 = Grid.Size, x1 = 0, y0 = Grid.Size, y1 = 0, n = 0;
			for (int y = 0; y < Grid.Size; ++y) for (int x = 0; x < Grid.Size; ++x) if (hatch[y * Grid.Size + x]) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); ++n; }
			return n + " cells, " + ((x0 + 0.5f) / Grid.Size * 2 - 1) * Grid.Half + ".." + ((x1 + 0.5f) / Grid.Size * 2 - 1) * Grid.Half + " " + ((y0 + 0.5f) / Grid.Size * 2 - 1) * Grid.Half + ".." + ((y1 + 0.5f) / Grid.Size * 2 - 1) * Grid.Half;
		}

		// How far down the hatch goes, measured along "up" from the middle of the join. Not a number if it has no shape of its own.
		public float HatchLowest(Vector2 up)
		{
			float lowest = float.NaN;
			for (int i = 0; i < hatch.Length; ++i)
			{
				if (!hatch[i]) continue;
				float high = Grid.Center(i % Grid.Size) * up.x + Grid.Center(i / Grid.Size) * up.y - Grid.Cell * 0.5f;
				if (float.IsNaN(lowest) || high < lowest) lowest = high;
			}
			return lowest;
		}

		// How far the hatch reaches beyond a shape, at most. 0 if all of it is inside.
		public float HatchBeyond(Opening shape)
		{
			float most = 0;
			for (int i = 0; i < hatch.Length; ++i)
			{
				if (hatch[i]) most = Math.Max(most, shape.DistanceAt(Grid.Center(i % Grid.Size), Grid.Center(i / Grid.Size)));
			}
			return most;
		}

		// How far into the cabin the wall comes right around where the hatch was, where the hatch reached beyond a shape.
		// That's what a panel over the hatch's place lies on. Some hatches sit in a hollow of their own, and a panel level
		// with the wall around the hollow would hang in the air in front of it. Not a number if there's no wall there.
		public float HatchEdgeDepth(Opening shape)
		{
			List<float> depths = new List<float>();
			for (int i = 0; i < hatch.Length; ++i)
			{
				if (!hasWall[i] || wall[i].Depth < SliceDepth) continue;
				int x = i % Grid.Size, y = i / Grid.Size;
				if (shape.DistanceAt(Grid.Center(x), Grid.Center(y)) <= 0) continue;
				bool isAtEdge = false; // the hatch covered this cell and not the one next to it, or the other way round
				for (int dy = -1; dy <= 1 && !isAtEdge; ++dy)
				{
					for (int dx = -1; dx <= 1 && !isAtEdge; ++dx) isAtEdge = Grid.Inside(x + dx, y + dy) && hatch[(y + dy) * Grid.Size + x + dx] != hatch[i];
				}
				if (isAtEdge) depths.Add(wall[i].Depth);
			}
			if (depths.Count < 3) return float.NaN;
			depths.Sort();
			return depths[depths.Count / 20]; // (the odd cell that comes further in is a handle or a bolt)
		}

		// The wall's depth near a spot, or not a number if there's no wall within two cells of it. Only a stretch of wall
		// counts: a rung or a pipe that crosses the place a hatch was in is no wall to stand a frame on.
		public float WallDepthNear(float x, float y)
		{
			int cx = Grid.Index(x), cy = Grid.Index(y);
			float best = float.MaxValue, depth = float.NaN;
			for (int dy = -2; dy <= 2; ++dy)
			{
				for (int dx = -2; dx <= 2; ++dx)
				{
					if (!Grid.Inside(cx + dx, cy + dy)) continue;
					int i = (cy + dy) * Grid.Size + cx + dx;
					if (!hasWall[i] || wall[i].Depth < SliceDepth) continue;
					float ox = Grid.Center(cx + dx) - x, oy = Grid.Center(cy + dy) - y;
					if (ox * ox + oy * oy >= best || !IsBroad(cx + dx, cy + dy)) continue;
					best = ox * ox + oy * oy;
					depth = Math.Min(0, wall[i].Depth + Math.Max(-Grid.Cell, Math.Min(Grid.Cell, -wall[i].SlopeX * ox - wall[i].SlopeY * oy)));
				}
			}
			return depth;
		}

		// Whether the wall goes on around a cell at about the same depth, over half of what's within two cells of it
		bool IsBroad(int x, int y)
		{
			float depth = wall[y * Grid.Size + x].Depth;
			int count = 0;
			for (int dy = -2; dy <= 2; ++dy)
			{
				for (int dx = -2; dx <= 2; ++dx)
				{
					if (!Grid.Inside(x + dx, y + dy)) continue;
					int i = (y + dy) * Grid.Size + x + dx;
					if (hasWall[i] && wall[i].Depth >= SliceDepth && Math.Abs(wall[i].Depth - depth) < 0.05f) ++count;
				}
			}
			return count >= 12;
		}

		public bool IsNearHatch(float x, float y, int near = 3) // (cells)
		{
			int cx = Grid.Index(x), cy = Grid.Index(y);
			for (int dy = -near; dy <= near; ++dy) for (int dx = -near; dx <= near; ++dx) if (Grid.Inside(cx + dx, cy + dy) && hatch[(cy + dy) * Grid.Size + cx + dx]) return true;
			return false;
		}

		// In a small hub, the ways out to the other ports start right beside this one, and slicing would go through them.
		// One side door is fine; hubs have them all around.
		public bool IsCrowded
		{
			get
			{
				const float HatchRadius = 0.35f;
				int beside = 0;
				foreach (Vector3 other in otherHatches)
				{
					float across = (float)Math.Sqrt(other.x * other.x + other.y * other.y);
					if (across > HatchRadius && across < 1 && other.z * outward + HatchRadius > WallDepth - WallZone) ++beside;
				}
				return beside > 1;
			}
		}

		// How deep the wall is at a point, for walls that partly stay
		public float WallDepthAt(float x, float y)
		{
			int cx = Grid.Index(x), cy = Grid.Index(y);
			float best = float.MaxValue, depth = WallDepth;
			for (int dy = -2; dy <= 2; ++dy)
			{
				for (int dx = -2; dx <= 2; ++dx)
				{
					if (!Grid.Inside(cx + dx, cy + dy)) continue;
					int i = (cy + dy) * Grid.Size + cx + dx;
					if (!hasWall[i] || wall[i].Depth < SliceDepth) continue;
					float ox = Grid.Center(cx + dx) - x, oy = Grid.Center(cy + dy) - y;
					if (ox * ox + oy * oy >= best) continue;
					best = ox * ox + oy * oy;
					depth = wall[i].Depth + Math.Max(-Grid.Cell, Math.Min(Grid.Cell, -wall[i].SlopeX * ox - wall[i].SlopeY * oy));
				}
			}
			return Math.Min(depth, 0);
		}

		// How deep the wall is along a line, from one end (0) to the other (1)
		public struct RimPart { public float From, To, Depth0, Depth1; }

		// Follows a wall that partly stays exactly, steps and slopes included. Finds nothing where the wall has a hole.
		public List<RimPart> RimAlong(float x0, float y0, float x1, float y1, float faceX, float faceY)
		{
			const float Away = 0.002f, Shortest = 0.0004f; // just past where it's cut
			List<RimPart> rim = new List<RimPart>();
			float dx = x1 - x0, dy = y1 - y0, length = (float)Math.Sqrt(dx * dx + dy * dy);
			if (length < 1e-5f) return rim;
			dx /= length; dy /= length;
			x0 -= faceX * Away; y0 -= faceY * Away;

			List<RimPart> pieces = new List<RimPart>();
			List<float> breaks = new List<float> { 0, 1 };
			float[] off = new float[3], along = new float[3], t = new float[2], depth = new float[2];
			for (int i = 0; i + 2 < surfaces.Count; i += 3)
			{
				for (int k = 0; k < 3; ++k)
				{
					Vector3 p = surfaces[i + k];
					off[k] = (p.x - x0) * faceX + (p.y - y0) * faceY;
					along[k] = ((p.x - x0) * dx + (p.y - y0) * dy) / length;
				}
				if (Math.Max(along[0], Math.Max(along[1], along[2])) <= 0 || Math.Min(along[0], Math.Min(along[1], along[2])) >= 1) continue;
				int found = 0;
				for (int k = 0; k < 3 && found < 2; ++k)
				{
					int n = (k + 1) % 3;
					if (off[k] > 0 == off[n] > 0) continue;
					float at = off[k] / (off[k] - off[n]);
					t[found] = along[k] + (along[n] - along[k]) * at;
					depth[found++] = (surfaces[i + k].z + (surfaces[i + n].z - surfaces[i + k].z) * at) * outward;
				}
				if (found < 2 || Math.Abs(t[1] - t[0]) * length < Shortest) continue;
				int first = t[0] < t[1] ? 0 : 1;
				RimPart piece = new RimPart { From = t[first], To = t[1 - first], Depth0 = depth[first], Depth1 = depth[1 - first] };
				if (piece.To <= 0 || piece.From >= 1 || Math.Max(piece.Depth0, piece.Depth1) < SliceDepth) continue;
				pieces.Add(piece);
				breaks.Add(piece.From);
				breaks.Add(piece.To);
			}

			breaks.RemoveAll(b => b < 0 || b > 1);
			breaks.Sort();
			for (int i = 0; i + 1 < breaks.Count; ++i)
			{
				if ((breaks[i + 1] - breaks[i]) * length < Shortest) { breaks.RemoveAt(i + 2 < breaks.Count ? i + 1 : i); --i; if (breaks.Count < 3) break; continue; }
			}
			for (int i = 0; i + 1 < breaks.Count; ++i)
			{
				float from = breaks[i], to = breaks[i + 1], middle = (from + to) * 0.5f, best = float.MaxValue;
				RimPart part = new RimPart { From = from, To = to, Depth0 = float.NaN, Depth1 = float.NaN };
				foreach (RimPart piece in pieces)
				{
					if (piece.From > middle || piece.To < middle) continue;
					float slope = (piece.Depth1 - piece.Depth0) / (piece.To - piece.From), here = piece.Depth0 + slope * (middle - piece.From);
					if (here >= best || here < SliceDepth) continue;
					best = here;
					part.Depth0 = Math.Min(0, Math.Max(SliceDepth, piece.Depth0 + slope * (from - piece.From)));
					part.Depth1 = Math.Min(0, Math.Max(SliceDepth, piece.Depth0 + slope * (to - piece.From)));
				}
				if (rim.Count > 0)
				{
					// the same flat bit of wall carrying on
					RimPart last = rim[rim.Count - 1];
					float slope = (last.Depth1 - last.Depth0) / (last.To - last.From);
					bool isSame = float.IsNaN(last.Depth0) && float.IsNaN(part.Depth0) || Math.Abs(last.Depth1 - part.Depth0) < 0.0008f && Math.Abs(last.Depth1 + slope * (part.To - part.From) - part.Depth1) < 0.0008f;
					if (isSame) { last.To = part.To; last.Depth1 = part.Depth1; rim[rim.Count - 1] = last; continue; }
				}
				rim.Add(part);
			}
			return rim;
		}

		// Frees the detailed picture once the cut is planned. A station can have dozens of these.
		public void ForgetDetails()
		{
			cells = null;
			surfaces = null;
			wall = null;
			hasWall = null;
		}
	}

	// Cuts the opening out of one mesh. New vertices are described as blends of existing ones,
	// so the caller can blend texture coordinates and normals the same way.
	class MeshCut
	{
		public struct Blend { public int A, B; public float T; }

		readonly Opening opening;
		readonly float outward, sliceDepth, margin, smallestEdge;
		readonly List<Vector3> points;
		readonly Dictionary<long, int> middles = new Dictionary<long, int>();
		public readonly List<Blend> Added = new List<Blend>();
		public readonly Dictionary<int, Vector2> NewUV = new Dictionary<int, Vector2>(); // vertices that get a different texture position
		public bool Changed { get; private set; }

		// Removes everything past sliceDepth that's inside the opening, or within margin of it
		public MeshCut(Opening opening, float outward, float sliceDepth, float margin, IList<Vector3> points, float smallestEdge)
		{
			this.opening = opening;
			this.outward = outward;
			this.sliceDepth = sliceDepth;
			this.margin = margin;
			this.smallestEdge = smallestEdge;
			this.points = new List<Vector3>(points);
		}

		float Depth(int i) { return points[i].z * outward - sliceDepth; }
		float Outside(int i) { return opening.DistanceAt(points[i].x, points[i].y) - margin; }

		// Repaints the end of the cabin's own walls where the pattern restarts further back, so it matches the lining
		public List<int> Repaint(IList<int> triangles, List<Segment> lines)
		{
			List<int> result = new List<int>(triangles.Count);
			float deepest = float.MaxValue;
			foreach (Segment line in lines) if (line.Back > 0) deepest = Math.Min(deepest, -line.Back);
			for (int t = 0; t + 2 < triangles.Count; t += 3)
			{
				int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
				Segment line = Math.Max(Depth(a), Math.Max(Depth(b), Depth(c))) > deepest ? LineUnder(a, b, c, lines) : null;
				if (line == null) { Emit(a, b, c, result); continue; }

				Changed = true;
				List<int> rest = new List<int> { a, b, c };
				float level = -line.Back;
				bool first = true;
				for (int guard = 0; rest.Count >= 3 && guard < 100; ++guard)
				{
					List<int> below = new List<int>(), above = new List<int>();
					Split(rest, level, below, above);
					if (first) Fan(below, result); // behind where it restarts: leave alone
					else Paint(below, line, result);
					first = false;
					rest = above;
					if (line.Reach < 0.01f) { Paint(rest, line, result); break; }
					level += line.Reach;
				}
			}
			return result;
		}

		Segment LineUnder(int a, int b, int c, List<Segment> lines)
		{
			Vector3 pa = points[a], pb = points[b], pc = points[c], normal = Vector3.Cross(pb - pa, pc - pa).normalized;
			if (Math.Abs(normal.z) > 0.03f) return null;
			float x = (pa.x + pb.x + pc.x) / 3, y = (pa.y + pb.y + pc.y) / 3;
			foreach (Segment line in lines)
			{
				if (line.Back <= 0 || line.FaceX * normal.x + line.FaceY * normal.y < 0.99f || line.DistanceTo(x, y) > 0.004f) continue;
				if (OffLine(line, pa) < 0.005f && OffLine(line, pb) < 0.005f && OffLine(line, pc) < 0.005f) return line;
			}
			return null;
		}

		static float OffLine(Segment line, Vector3 p) { return Math.Abs((p.x - line.X0) * line.FaceX + (p.y - line.Y0) * line.FaceY); }

		void Split(List<int> shape, float level, List<int> below, List<int> above)
		{
			for (int i = 0; i < shape.Count; ++i)
			{
				int a = shape[i], b = shape[(i + 1) % shape.Count];
				float da = Depth(a) - level, db = Depth(b) - level;
				(da <= 0 ? below : above).Add(a);
				if ((da <= 0) == (db <= 0)) continue;
				int middle = Between(a, b, da / (da - db));
				below.Add(middle);
				above.Add(middle);
			}
		}

		void Paint(List<int> shape, Segment line, List<int> result)
		{
			if (shape.Count < 3) return;
			float dx = line.X1 - line.X0, dy = line.Y1 - line.Y0, length = dx * dx + dy * dy;
			for (int i = 0; i < shape.Count; ++i)
			{
				Vector3 p = points[shape[i]];
				int copy = Between(shape[i], shape[i], 0);
				NewUV[copy] = line.TextureAt(((p.x - line.X0) * dx + (p.y - line.Y0) * dy) / length, Math.Max(0, Depth(shape[i]) + line.Back));
				shape[i] = copy;
			}
			Fan(shape, result);
		}

		static void Fan(List<int> shape, List<int> result)
		{
			for (int i = 1; i + 1 < shape.Count; ++i) Emit(shape[0], shape[i], shape[i + 1], result);
		}

		public List<int> Cut(IList<int> triangles)
		{
			List<int> result = new List<int>(triangles.Count);
			for (int t = 0; t + 2 < triangles.Count; t += 3) Slice(triangles[t], triangles[t + 1], triangles[t + 2], result);
			return result;
		}

		// First split the triangle exactly along the slice, so the cabin side keeps a dead straight edge
		void Slice(int a, int b, int c, List<int> result)
		{
			float da = Depth(a), db = Depth(b), dc = Depth(c);
			if (Math.Max(da, Math.Max(db, dc)) <= 1e-5f || !opening.MightTouch(points[a], points[b], points[c], margin))
			{
				Emit(a, b, c, result);
				return;
			}
			bool pa = da > 0, pb = db > 0, pc = dc > 0;
			if (pa && pb && pc) { Trim(a, b, c, result, 0); return; }

			// rotate so that a is the odd one out
			if (pa == pc) { int t = a; a = b; b = c; c = t; float d = da; da = db; db = dc; dc = d; pa = pb; }
			else if (pa == pb) { int t = c; c = b; b = a; a = t; float d = dc; dc = db; db = da; da = d; pa = pc; }
			int x = Between(a, b, da / (da - db)), y = Between(a, c, da / (da - dc));
			if (pa)
			{
				Trim(a, x, y, result, 0);
				Emit(x, b, c, result);
				Emit(x, c, y, result);
			}
			else
			{
				Emit(a, x, y, result);
				Trim(x, b, c, result, 0);
				Trim(x, c, y, result, 0);
			}
		}

		void Trim(int a, int b, int c, List<int> result, int level)
		{
			float oa = Outside(a), ob = Outside(b), oc = Outside(c);
			float ab = Length(a, b), bc = Length(b, c), ca = Length(c, a);
			float longest = Math.Max(ab, Math.Max(bc, ca));
			float reach = longest * 0.6f; // no point in the triangle is further than this from a corner

			if (Math.Min(oa, Math.Min(ob, oc)) > reach) { Emit(a, b, c, result); return; }
			if (Math.Max(oa, Math.Max(ob, oc)) < -reach) { Changed = true; return; }

			if (longest > smallestEdge && level < 24)
			{
				if (longest == ab) { int m = Middle(a, b); Trim(a, m, c, result, level + 1); Trim(m, b, c, result, level + 1); }
				else if (longest == bc) { int m = Middle(b, c); Trim(a, b, m, result, level + 1); Trim(a, m, c, result, level + 1); }
				else { int m = Middle(c, a); Trim(a, b, m, result, level + 1); Trim(m, b, c, result, level + 1); }
				return;
			}

			bool ka = oa >= 0, kb = ob >= 0, kc = oc >= 0;
			if (ka && kb && kc) { Emit(a, b, c, result); return; }
			Changed = true;
			if (!ka && !kb && !kc) return;

			if (ka == kc) { int t = a; a = b; b = c; c = t; float o = oa; oa = ob; ob = oc; oc = o; ka = kb; }
			else if (ka == kb) { int t = c; c = b; b = a; a = t; float o = oc; oc = ob; ob = oa; oa = o; ka = kc; }
			int x = Between(a, b, oa / (oa - ob)), y = Between(a, c, oa / (oa - oc));
			if (ka) Emit(a, x, y, result);
			else { Emit(x, b, c, result); Emit(x, c, y, result); }
		}

		static void Emit(int a, int b, int c, List<int> result)
		{
			result.Add(a);
			result.Add(b);
			result.Add(c);
		}

		float Length(int a, int b)
		{
			float x = points[a].x - points[b].x, y = points[a].y - points[b].y, z = points[a].z - points[b].z;
			return (float)Math.Sqrt(x * x + y * y + z * z);
		}

		int Middle(int a, int b)
		{
			long key = ((long)Math.Min(a, b) << 32) | (uint)Math.Max(a, b);
			int index;
			if (!middles.TryGetValue(key, out index))
			{
				index = Between(a, b, 0.5f);
				middles[key] = index;
			}
			return index;
		}

		int Between(int a, int b, float t)
		{
			Vector3 p = points[a], q = points[b];
			points.Add(new Vector3(p.x + (q.x - p.x) * t, p.y + (q.y - p.y) * t, p.z + (q.z - p.z) * t));
			Added.Add(new Blend { A = a, B = b, T = t });
			return points.Count - 1;
		}
	}
}
