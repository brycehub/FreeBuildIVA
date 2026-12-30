// Where two cabins don't have the same shape, taking the whole wall out leaves edges that follow every beam and shelf of
// both of them. Such a wall gets a doorway instead: one plain shape that fits in both cabins and keeps clear of what stands
// in them, with a frame around it on either side, a threshold, and a short passage in between. Through a floor it's a
// round hole.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA
{
	// The shape of it, seen along the join
	class DoorShape
	{
		public Vector2 Up = Vector2.up, Right = new Vector2(1, 0);
		public float From, To, Sill, Top, Corner; // measured from the middle of the join, along Right and Up
		public bool IsRound; // a hole, all of it within Radius of Middle
		public float Radius;
		public Vector2 Middle; // (across and high, like the others)
		public readonly float[] CutFrom = new float[2]; // the depth at which each cabin's wall gets cut. Everything from there on goes.
		public readonly float[] Rise = new float[2]; // how far above each cabin's floor the sill is
		public readonly bool[] HasRamp = new bool[2];
		public float Score;
		public bool IsTight; // something stands right behind it
		public bool[] Cells; // where it could have gone, for testing
		public ClearSpace[] Clear; // what it was fitted into
		public float[] Floors;
		public Segment[] FloorLooks; // what each cabin's floor looks like

		public float Width { get { return IsRound ? 2 * Radius : To - From; } }
		public float Height { get { return IsRound ? 2 * Radius : Top - Sill; } }

		public Vector2 At(float across, float high) { return Right * across + Up * high; }

		// Its outline, anticlockwise. "wider" moves the sides and the top out, for the frame around it.
		// A doorway starts at the bottom on the right and ends at the bottom on the left, so its last edge is the sill.
		public List<Vector2> Loop(float wider = 0)
		{
			List<Vector2> loop = new List<Vector2>();
			if (IsRound)
			{
				const int Sides = 36;
				for (int i = 0; i < Sides; ++i)
				{
					double angle = i * 2 * Math.PI / Sides;
					loop.Add(At(Middle.x + (Radius + wider) * (float)Math.Cos(angle), Middle.y + (Radius + wider) * (float)Math.Sin(angle)));
				}
				return loop;
			}
			const int Steps = 6;
			float from = From - wider, to = To + wider, top = Top + wider, round = Corner + wider;
			loop.Add(At(to, Sill));
			for (int i = 0; i <= Steps; ++i)
			{
				double angle = i * Math.PI / (2 * Steps);
				loop.Add(At(to - round + round * (float)Math.Cos(angle), top - round + round * (float)Math.Sin(angle)));
			}
			for (int i = 0; i <= Steps; ++i)
			{
				double angle = Math.PI / 2 + i * Math.PI / (2 * Steps);
				loop.Add(At(from + round + round * (float)Math.Cos(angle), top - round + round * (float)Math.Sin(angle)));
			}
			loop.Add(At(from, Sill));
			return loop;
		}
	}

	// Where there's nothing in the way behind a cabin's end wall: a fine grid, seen along the join and turned so that up is up
	class ClearSpace
	{
		public const float Step = 0.02f, Half = 1.7f;
		public const float Each = 0.04f; // how far apart the places are where it looks, going into the cabin
		public const int Size = 170;
		const float Deep = 0.2f;

		// The places where it looks, from just in front of the wall to a bit beyond everything that belongs to the wall.
		// Usual is the first one that's behind all of that.
		public readonly List<float> Depths = new List<float>();
		public int Usual;

		// Nothing at all goes through there at one depth. Cutting the wall from that depth on leaves nothing cut in half.
		public readonly List<bool[]> Empty = new List<bool[]>(); // each row by row, from the bottom

		// Nothing of any size is there at one depth: a doorway that has this behind it doesn't open onto the side of a locker.
		// A ladder or a pipe may be there though.
		public readonly List<bool[]> Roomy = new List<bool[]>();

		public ClearSpace(float wall, float slice)
		{
			for (float depth = wall - 0.03f; depth > slice + Each * 0.5f; depth -= Each) Depths.Add(depth);
			Usual = Depths.Count;
			for (float depth = slice; depth > slice - Deep - 1e-4f; depth -= Each) Depths.Add(depth);
		}

		// Where a doorway can go if the wall is cut from one of the depths on: what's nearer the wall than that goes with it.
		// "strict" also asks for room behind it, and for nothing to be left standing there that belonged to the wall.
		public bool[] ClearFrom(int depth, bool strict)
		{
			if (depth >= Empty.Count) return null;
			bool[] cells = (bool[])Empty[depth].Clone();
			if (!strict) return cells;
			for (int other = Math.Min(depth + 1, Usual); other < Empty.Count; ++other)
			{
				// Nearer the wall than the cut the cabin still has to be this wide, or the doorway would be wider than the
				// passage it's at the end of. A shelf or a sill there doesn't matter, that goes.
				if (other == depth) continue;
				bool[] there = other > depth && other <= Usual ? Empty[other] : Roomy[other];
				for (int i = 0; i < cells.Length; ++i) cells[i] &= there[i];
			}
			return cells;
		}

		public float Bottom = float.NaN; // how far down the cabin goes below the hatch, right behind its wall

		// Which cells are in a cabin's open space, going by its outline. Along a row, a surface that faces the way we're going
		// starts open space and one that faces us ends it. The same is done along the columns and only what both agree on
		// counts: a hole in the outline, where a side hatch is, makes one of them run on but hardly ever both. Then only what
		// can be reached from the hatch is kept. Null if the hatch itself isn't in the open.
		public static bool[] Open(List<Segment> outline, Vector2 up, Vector2 right)
		{
			bool[][] seen = { new bool[Size * Size], new bool[Size * Size] };
			List<KeyValuePair<float, bool>> crossings = new List<KeyValuePair<float, bool>>();
			for (int pass = 0; pass < 2; ++pass)
			{
				Vector2 along = pass == 0 ? right : up, across = pass == 0 ? up : right;
				for (int line = 0; line < Size; ++line)
				{
					float level = At(line);
					crossings.Clear();
					foreach (Segment s in outline)
					{
						float a = s.X0 * across.x + s.Y0 * across.y - level, b = s.X1 * across.x + s.Y1 * across.y - level, faces = s.FaceX * along.x + s.FaceY * along.y;
						if ((a < 0) == (b < 0) || Math.Abs(faces) < 1e-4f) continue;
						float t = a / (a - b);
						crossings.Add(new KeyValuePair<float, bool>((s.X0 + (s.X1 - s.X0) * t) * along.x + (s.Y0 + (s.Y1 - s.Y0) * t) * along.y, faces > 0));
					}
					// where two are in the same place, the one that ends open space comes first: that's a thin panel seen edge on
					crossings.Sort((p, q) => p.Key != q.Key ? p.Key.CompareTo(q.Key) : p.Value.CompareTo(q.Value));
					bool isOpen = false;
					int next = 0;
					for (int cell = 0; cell < Size; ++cell)
					{
						float at = At(cell);
						while (next < crossings.Count && crossings[next].Key < at) isOpen = crossings[next++].Value;
						seen[pass][pass == 0 ? line * Size + cell : cell * Size + line] = isOpen;
					}
				}
			}
			bool[] both = new bool[Size * Size];
			for (int i = 0; i < both.Length; ++i) both[i] = seen[0][i] && seen[1][i];

			// start as near to the middle of the join as there's open space
			int middle = Index(0), start = -1;
			float nearest = 0.4f;
			for (int row = middle - 20; row <= middle + 20; ++row)
			{
				for (int column = middle - 20; column <= middle + 20; ++column)
				{
					float far = (float)Math.Sqrt(At(row) * At(row) + At(column) * At(column));
					if (!both[row * Size + column] || far >= nearest) continue;
					nearest = far;
					start = row * Size + column;
				}
			}
			if (start < 0) return null;
			bool[] reached = new bool[Size * Size];
			Stack<int> todo = new Stack<int>();
			todo.Push(start);
			reached[start] = true;
			while (todo.Count > 0)
			{
				int i = todo.Pop(), row = i / Size, column = i % Size;
				foreach (int other in new[] { column > 0 ? i - 1 : -1, column < Size - 1 ? i + 1 : -1, row > 0 ? i - Size : -1, row < Size - 1 ? i + Size : -1 })
				{
					if (other < 0 || reached[other] || !both[other]) continue;
					reached[other] = true;
					todo.Push(other);
				}
			}
			return reached;
		}

		public static float At(int i) { return (i + 0.5f) * Step - Half; }
		public static int Index(float v) { return Math.Max(0, Math.Min(Size - 1, (int)Math.Floor((v + Half) / Step))); }
	}

	partial class WallRemover
	{
		const float FrameWide = 0.05f, FrameThick = 0.02f;
		const float DoorMargin = 0.06f; // how much wall has to be left beside a doorway and above it, for the frame to sit on
		const float Lip = 0.004f; // how far above the floor a doorway starts, so the floor itself isn't cut
		const float Steepest = 0.13f; // a step higher than this gets a ramp

		// A ladder often runs through a hatch from one deck to the next, or a rail does. Whatever only ever crosses the wall
		// where the hatch was is left alone: it isn't in the way of an opening, and it isn't cut.
		static void FindWhatGoesThrough(int side, EndView view, List<Piece> pieces)
		{
			List<Segment> lines = new List<Segment>();
			foreach (Piece piece in pieces)
			{
				piece.GoesThrough = false;
				if (piece.IsHatch || (piece.IsProp && piece.Prop.IsHatch) || piece.Collider != null) continue; // (what's solid there always goes, or the way could stay shut)
				lines.Clear();
				foreach (float depth in new[] { view.WallDepth - 0.03f, view.SliceDepth })
				{
					foreach (int[] triangles in piece.Triangles) Slicer.Add(lines, side, view.Outward, depth, -1, piece.Points, triangles, null, null);
				}
				if (lines.Count == 0) continue;
				piece.GoesThrough = true;
				foreach (Segment s in lines)
				{
					if (view.IsNearHatch((s.X0 + s.X1) * 0.5f, (s.Y0 + s.Y1) * 0.5f, 1)) continue;
					piece.GoesThrough = false;
					break;
				}
			}
		}

		static ClearSpace FindClearSpace(int side, EndView view, List<Piece> pieces, Vector2 up, Vector2 right)
		{
			const float Tiny = 0.08f;
			const int Thin = 2; // cells: twice this is the widest thing that doesn't count as having any size
			int size = ClearSpace.Size;
			ClearSpace clear = new ClearSpace(view.WallDepth, view.SliceDepth);
			for (int depth = 0; depth < clear.Depths.Count; ++depth)
			{
				List<Segment> outline = Slice(side, view, clear.Depths[depth], pieces, true);
				Slicer.DropOuterSkins(outline);
				if (Debugging) Sketch("_out" + (side == 0 ? "A" : "B") + depth, outline);
				bool[] here = ClearSpace.Open(outline, up, right);
				if (here == null)
				{
					if (depth == clear.Usual) return null;
					if (depth > clear.Usual) break; // something stands in the middle further in. You could get through the door before, so go by what's nearer.
					clear.Empty.Add(new bool[size * size]); // (this close to the wall it can be inside the hatch's own surround)
					clear.Roomy.Add(null);
					continue;
				}
				if (depth == clear.Usual)
				{
					// how far down it goes: the floor, unless that's a deck that stops short of the wall
					List<float> lowest = new List<float>();
					for (int column = ClearSpace.Index(-0.2f); column <= ClearSpace.Index(0.2f); ++column)
					{
						int low, high;
						if (RunThrough(here, column, out low, out high) && low > 0) lowest.Add(ClearSpace.At(low) - ClearSpace.Step / 2);
					}
					lowest.Sort();
					if (lowest.Count > 5) clear.Bottom = lowest[lowest.Count / 2];
				}

				bool[] empty = (bool[])here.Clone();
				clear.Empty.Add(empty);
				float[] runs = Slicer.RunLengths(outline);
				for (int n = 0; n < outline.Count; ++n)
				{
					if (runs[n] < Tiny) continue; // a bolt, a stud
					Segment s = outline[n];
					float length = Mathf.Sqrt((s.X1 - s.X0) * (s.X1 - s.X0) + (s.Y1 - s.Y0) * (s.Y1 - s.Y0));
					int steps = 1 + (int)(length / (ClearSpace.Step * 0.5f));
					for (int k = 0; k <= steps; ++k)
					{
						float x = s.X0 + (s.X1 - s.X0) * k / steps, y = s.Y0 + (s.Y1 - s.Y0) * k / steps;
						empty[ClearSpace.Index(x * up.x + y * up.y) * size + ClearSpace.Index(x * right.x + y * right.y)] = false;
					}
				}

				if (Debugging) SketchCells("_empty" + (side == 0 ? "A" : "B") + depth, empty, up, right);
				Spread(here, Thin, true);
				Spread(here, Thin, false);
				clear.Roomy.Add(here);
			}
			return clear;
		}

		// Grows what's clear by a few cells, or what isn't
		static void Spread(bool[] cells, int by, bool clear)
		{
			int size = ClearSpace.Size;
			bool[] rows = new bool[cells.Length];
			for (int pass = 0; pass < 2; ++pass)
			{
				bool[] from = pass == 0 ? cells : rows, to = pass == 0 ? rows : cells;
				for (int row = 0; row < size; ++row)
				{
					for (int column = 0; column < size; ++column)
					{
						bool found = false;
						for (int k = -by; k <= by && !found; ++k)
						{
							int r = pass == 0 ? row : row + k, c = pass == 0 ? column + k : column;
							found = r >= 0 && c >= 0 && r < size && c < size ? from[r * size + c] == clear : !clear;
						}
						to[row * size + column] = found ? clear : !clear;
					}
				}
			}
		}

		// How high the floor is behind the door, and what it looks like there. Mostly that's the first level thing you can see
		// below the middle of the join: the cabin's outline doesn't say, many have a deck lying in a round hull. But a box can
		// stand there too, so nothing above the bottom of the hatch counts. Not a number if there's no floor.
		static float FloorOf(EndView view, List<Piece> pieces, Vector2 up, Vector2 right, ClearSpace clear, out Segment look)
		{
			const float Furthest = 1.6f, Same = 0.03f;
			List<KeyValuePair<float, Segment>> found = new List<KeyValuePair<float, Segment>>();
			Vector3 up3 = up, right3 = right;
			look = null;
			foreach (float back in new[] { 0.06f, 0.16f, 0.28f, 0.42f, 0.56f })
			{
				foreach (float aside in new[] { -0.24f, -0.12f, 0, 0.12f, 0.24f })
				{
					Vector3 from = right3 * aside + Vector3.forward * ((view.SliceDepth - back) * view.Outward);
					float nearest = Furthest;
					Segment there = null;
					for (int n = 0; n < pieces.Count; ++n)
					{
						Piece piece = pieces[n];
						if (piece.IsHatch || piece.IsProp || !piece.IsVisible || piece.Filter == null) continue;
						for (int part = 0; part < piece.Triangles.Length; ++part)
						{
							if (part >= piece.CanCopyLook.Length || !piece.CanCopyLook[part]) continue; // glass, or leaves
							int[] triangles = piece.Triangles[part];
							for (int t = 0; t + 2 < triangles.Length; t += 3)
							{
								int i = triangles[t], j = triangles[t + 1], k = triangles[t + 2];
								Vector3 a = piece.Points[i], b = piece.Points[j], c = piece.Points[k];
								Vector3 normal = Vector3.Cross(b - a, c - a);
								float facing = Vector3.Dot(normal, up3);
								if (facing < normal.magnitude * 0.8f) continue; // not level, or seen from below
								float down = Vector3.Dot(from - a, normal) / facing; // how far below "from" its plane is
								if (!(down > 0) || down >= nearest) continue;
								Vector3 p = from - up3 * down;
								float u = Vector3.Dot(Vector3.Cross(c - b, p - b), normal), v = Vector3.Dot(Vector3.Cross(a - c, p - c), normal), w = Vector3.Dot(Vector3.Cross(b - a, p - a), normal);
								if (u < 0 || v < 0 || w < 0) continue;
								nearest = down;
								there = new Segment { Side = view.Outward > 0 ? 0 : 1, Look = n * 64 + part };
								if (!Has(piece.UV, piece)) continue;
								float sum = u + v + w;
								there.UV0 = there.UV1 = (piece.UV[i] * u + piece.UV[j] * v + piece.UV[k] * w) * (1 / sum);
								if (Has(piece.UV2, piece)) there.Light0 = there.Light1 = (piece.UV2[i] * u + piece.UV2[j] * v + piece.UV2[k] * w) * (1 / sum);
							}
						}
					}
					if (nearest < Furthest) found.Add(new KeyValuePair<float, Segment>(-nearest, there));
				}
			}
			found.Sort((p, q) => p.Key.CompareTo(q.Key));
			float limit = view.HatchLowest(up) + 0.05f, floor = float.NaN;
			if (float.IsNaN(limit))
			{
				if (found.Count < 6) return clear.Bottom;
				look = found[found.Count / 2].Value;
				return found[found.Count / 2].Key;
			}
			int most = 2;
			for (int i = 0; i < found.Count; ++i)
			{
				// the height most of them found: a step or a sill by the door isn't the floor
				int count = 1;
				while (i + count < found.Count && found[i + count].Key - found[i].Key < Same) ++count;
				if (count > most && found[i + count / 2].Key <= limit) { most = count; floor = found[i + count / 2].Key; look = found[i + count / 2].Value; }
				i += count - 1;
			}
			return float.IsNaN(floor) && clear.Bottom <= limit ? clear.Bottom : floor;
		}

		// The first and the last clear row in a column, going up and down from the height of the hatches. False if it's not clear there.
		static bool RunThrough(bool[] clear, int column, out int low, out int high)
		{
			int size = ClearSpace.Size, middle = ClearSpace.Index(0);
			low = high = middle;
			if (!clear[middle * size + column]) return false;
			while (low > 0 && clear[(low - 1) * size + column]) --low;
			while (high < size - 1 && clear[(high + 1) * size + column]) ++high;
			return true;
		}

		// The biggest doorway that has clear space behind all of it. It stands on the floor, or on whatever ledge a cabin has
		// along its wall there. About where the hatches were, but it may sit a little to one side if something is in the way.
		static DoorShape FitDoorway(bool[] clear, Vector2 up, Vector2 right, float floor)
		{
			const float Narrowest = 0.4f, Lowest = 0.55f, Widest = 1.3f, Aside = 0.3f, Highest = 0.25f; // (Widest: times its height)
			int size = ClearSpace.Size, first = ClearSpace.Index(floor + Lip) + 1, from = ClearSpace.Index(-1.5f), to = ClearSpace.Index(1.5f);
			float half = ClearSpace.Step / 2;
			int[] low = new int[size], high = new int[size];
			for (int column = from; column <= to; ++column)
			{
				if (!RunThrough(clear, column, out low[column], out high[column])) high[column] = -1;
			}
			DoorShape door = null;
			for (int c0 = from; c0 <= to; ++c0)
			{
				int bottom = first, top = int.MaxValue;
				for (int c1 = c0; c1 <= to && high[c1] >= 0; ++c1)
				{
					bottom = Math.Max(bottom, low[c1]);
					top = Math.Min(top, high[c1]);
					float left = ClearSpace.At(c0) - half + DoorMargin, rightmost = ClearSpace.At(c1) + half - DoorMargin;
					float sill = bottom <= first + 1 ? floor + Lip : ClearSpace.At(bottom) - half, ceiling = ClearSpace.At(top) + half - DoorMargin;
					float height = ceiling - sill, width = Math.Min(rightmost - left, height * Widest), rise = sill - floor;
					if (rise > Highest || height < Lowest) break;
					if (rightmost - left < Narrowest) continue;
					float center = Math.Max(left + width / 2, Math.Min(rightmost - width / 2, 0)); // in line with the hatches if that's possible
					float score = width * height * (1 - Math.Abs(center)) * (1 - 1.5f * rise);
					if (Math.Abs(center) > Aside || (door != null && score <= door.Score)) continue;
					door = new DoorShape { Up = up, Right = right, From = center - width / 2, To = center + width / 2, Sill = sill, Top = ceiling, Score = score };
				}
			}
			if (door != null) door.Corner = Math.Min(0.1f, Math.Min(door.Width, door.Height) * 0.2f);
			return door;
		}

		// A round one, as big as fits. Also about in the middle.
		static DoorShape FitHole(bool[] clear, Vector2 up, Vector2 right)
		{
			const float Smallest = 0.24f, Biggest = 0.55f, Aside = 0.24f;
			// A hole in line with the two hatches beats any bigger one beside them: round hatches sit in the middle of what the
			// cabin has around them, a ring, a hollow, the top of a ladder, and a hole off to one side cuts across all that.
			const float OffAxis = 1.3f;
			int size = ClearSpace.Size, middle = ClearSpace.Index(0), reach = (int)((Aside + Biggest + DoorMargin) / ClearSpace.Step) + 3, wide = 2 * reach + 1;
			// how far each cell is from the nearest thing in the way, going from cell to cell straight or at a slant
			float[] far = new float[wide * wide];
			const float Straight = ClearSpace.Step, Slant = ClearSpace.Step * 1.4142f;
			for (int pass = 0; pass < 2; ++pass)
			{
				for (int n = 0; n < far.Length; ++n)
				{
					int i = pass == 0 ? n : far.Length - 1 - n, row = i / wide, column = i % wide, r = middle - reach + row, c = middle - reach + column;
					if (pass == 0) far[i] = r >= 0 && c >= 0 && r < size && c < size && clear[r * size + c] ? float.MaxValue : 0;
					if (far[i] == 0) continue;
					int back = pass == 0 ? -1 : 1;
					if (row + back < 0 || row + back >= wide || column + back < 0 || column + back >= wide || column - back < 0 || column - back >= wide) { far[i] = Math.Min(far[i], Straight); continue; }
					far[i] = Math.Min(far[i], Math.Min(Math.Min(far[i + back] + Straight, far[i + back * wide] + Straight), Math.Min(far[i + back * wide + back] + Slant, far[i + back * wide - back] + Slant)));
				}
			}
			DoorShape hole = null;
			int around = (int)(Aside / ClearSpace.Step);
			for (int row = -around; row <= around; row += 2)
			{
				for (int column = -around; column <= around; column += 2)
				{
					float x = column * ClearSpace.Step, y = row * ClearSpace.Step, off = (float)Math.Sqrt(x * x + y * y);
					if (off > Aside) continue;
					// (that way of measuring comes out up to a twelfth too long)
					float radius = Math.Min(Biggest, far[(reach + row) * wide + reach + column] * 0.92f - ClearSpace.Step - DoorMargin), score = radius - off * OffAxis;
					if (radius < Smallest || (hole != null && score <= hole.Score)) continue;
					hole = new DoorShape { IsRound = true, Radius = radius, Middle = new Vector2(x + ClearSpace.Step / 2, y + ClearSpace.Step / 2), Up = up, Right = right, Score = score };
				}
			}
			return hole;
		}

		// Tries cutting each wall at several depths. A handle or a lamp next to the old hatch goes with the wall if the cut
		// starts behind it, while something that carries on into the cabin has to be kept clear of.
		static DoorShape FindDoorway(ClearSpace clearA, ClearSpace clearB, Vector2 up, Vector2 right, float floor)
		{
			const float Shallow = 0.06f; // how much better a doorway has to be for each step further from the usual depth
			bool[] clear = new bool[ClearSpace.Size * ClearSpace.Size];
			DoorShape best = null;
			// If nothing fits, the second time around it only has to be empty where the wall gets cut, and that can be right
			// at the wall. Then the doorway opens onto whatever stands behind it, as the hatch did, and none of that is touched.
			for (int attempt = 0; attempt < 2 && best == null; ++attempt)
			{
				for (int a = attempt == 0 ? clearA.Usual : 0; a < clearA.Empty.Count; ++a)
				{
					bool[] cellsA = clearA.ClearFrom(a, attempt == 0);
					for (int b = attempt == 0 ? clearB.Usual : 0; b < clearB.Empty.Count; ++b)
					{
						bool[] cellsB = clearB.ClearFrom(b, attempt == 0);
						for (int i = 0; i < clear.Length; ++i) clear[i] = cellsA[i] && cellsB[i];
						DoorShape door = float.IsNaN(floor) ? FitHole(clear, up, right) : FitDoorway(clear, up, right, floor);
						if (door == null) continue;
						door.Score *= 1 - Shallow * (Math.Abs(a - clearA.Usual) + Math.Abs(b - clearB.Usual));
						if (best != null && door.Score <= best.Score) continue;
						door.CutFrom[0] = clearA.Depths[a];
						door.CutFrom[1] = clearB.Depths[b];
						door.IsTight = attempt > 0;
						door.Cells = (bool[])clear.Clone();
						best = door;
					}
				}
			}
			return best;
		}

		// The look for a surface that's all in the colour of one spot of a cabin's wall or floor
		static int InOneColour(Lining lining, Segment spot, List<Piece> pieces)
		{
			Picture picture = PictureOf(spot.Look, pieces);
			return picture == null ? spot.Look : lining.PlainLook(spot.Look, picture.ColourAt((spot.UV0 + spot.UV1) * 0.5f)); // (a texture that can't be read: that spot of it then)
		}

		// One ordinary colour of a cabin's walls, not the black one from deep down in a groove
		static Segment PlainLook(List<Segment> outline, List<Piece> pieces)
		{
			List<KeyValuePair<float, Segment>> tones = new List<KeyValuePair<float, Segment>>();
			foreach (Segment s in outline)
			{
				Picture picture = s.Look < 0 ? null : PictureOf(s.Look, pieces);
				if (picture == null) continue;
				Vector3 tone = picture.At((s.UV0 + s.UV1) * 0.5f);
				float light = tone.x + tone.y + tone.z, length = Mathf.Sqrt((s.X1 - s.X0) * (s.X1 - s.X0) + (s.Y1 - s.Y0) * (s.Y1 - s.Y0));
				if (light < 0.45f) continue;
				for (float l = 0; l < length; l += 0.05f) tones.Add(new KeyValuePair<float, Segment>(light, s));
			}
			tones.Sort((p, q) => p.Key.CompareTo(q.Key));
			return tones.Count == 0 ? null : tones[tones.Count / 2].Value;
		}

		// What the wall around a doorway looks like: one spot of its texture, the usual one among those around the frame.
		// Not only right next to where the hatch was: many cabins have a shadow painted on the wall around their hatch, and a
		// panel in that colour looks like a dark plate.
		static Segment WallLook(int side, EndView view, List<Piece> pieces, DoorShape door, Opening shape)
		{
			float beyond = Math.Max(FrameWide, view.HatchBeyond(shape)); // (where the hatch was there's no wall)
			List<KeyValuePair<float, Segment>> tones = new List<KeyValuePair<float, Segment>>();
			float usual = UsualTone;
			AddTones(tones, side, view, pieces, door, beyond, 0.07f, 0.16f, 0.26f);
			if (tones.Count < 6)
			{
				// In a small cabin the end wall stops right outside its hatch, and further out there's only the side walls,
				// seen edge on. Then it looks right next to where the hatch was after all, and takes one of the lightest
				// spots there.
				AddTones(tones, side, view, pieces, door, beyond, 0.025f, 0.045f);
				usual = LightTone;
			}
			tones.Sort((p, q) => p.Key.CompareTo(q.Key));
			return tones.Count < 3 ? null : tones[(int)(tones.Count * usual)].Value;
		}

		// Adds the look of the wall at spots around a doorway, on rings so far beyond "beyond" from it, each with how light
		// the wall is there
		static void AddTones(List<KeyValuePair<float, Segment>> tones, int side, EndView view, List<Piece> pieces, DoorShape door, float beyond, params float[] rings)
		{
			List<Vector2> around = new List<Vector2>();
			foreach (float further in rings)
			{
				List<Vector2> loop = door.Loop(beyond + further);
				int count = door.IsRound ? loop.Count : loop.Count - 1; // not along the sill
				for (int n = 0; n < count; n += 2) around.Add((loop[n] + loop[(n + 1) % loop.Count]) * 0.5f);
			}
			foreach (Vector2 at in around)
			{
				float furthest = view.SliceDepth - 0.05f, limit = view.WallDepthAt(at.x, at.y) + 0.03f;
				Segment there = null;
				for (int index = 0; index < pieces.Count; ++index)
				{
					Piece piece = pieces[index];
					if (piece.IsHatch || piece.IsProp || !piece.IsVisible || piece.Filter == null || !Has(piece.UV, piece)) continue;
					for (int part = 0; part < piece.Triangles.Length; ++part)
					{
						if (part >= piece.CanCopyLook.Length || !piece.CanCopyLook[part] || piece.Pictures[part] == null) continue;
						int[] triangles = piece.Triangles[part];
						for (int t = 0; t + 2 < triangles.Length; t += 3)
						{
							int i = triangles[t], j = triangles[t + 1], k = triangles[t + 2];
							Vector3 a = piece.Points[i], b = piece.Points[j], c = piece.Points[k];
							if (Math.Min(a.x, Math.Min(b.x, c.x)) > at.x || Math.Max(a.x, Math.Max(b.x, c.x)) < at.x || Math.Min(a.y, Math.Min(b.y, c.y)) > at.y || Math.Max(a.y, Math.Max(b.y, c.y)) < at.y) continue;
							float area = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
							if (area * view.Outward > -1e-9f) continue; // edge on, or facing away from the cabin
							if (area * area < Facing * Facing * Vector3.Cross(b - a, c - a).sqrMagnitude) continue; // a side wall: no wall a doorway is in
							float u = ((at.x - a.x) * (c.y - a.y) - (at.y - a.y) * (c.x - a.x)) / area, v = ((b.x - a.x) * (at.y - a.y) - (b.y - a.y) * (at.x - a.x)) / area;
							if (u < 0 || v < 0 || u + v > 1) continue;
							float depth = (a.z + (b.z - a.z) * u + (c.z - a.z) * v) * view.Outward;
							if (depth <= furthest || depth > limit) continue;
							furthest = depth;
							there = new Segment { Side = side, Look = index * 64 + part };
							there.UV0 = there.UV1 = piece.UV[i] + (piece.UV[j] - piece.UV[i]) * u + (piece.UV[k] - piece.UV[i]) * v;
							if (Has(piece.UV2, piece)) there.Light0 = there.Light1 = piece.UV2[i] + (piece.UV2[j] - piece.UV2[i]) * u + (piece.UV2[k] - piece.UV2[i]) * v;
						}
					}
				}
				if (there == null) continue;
				Vector3 tone = PictureOf(there.Look, pieces).At(there.UV0);
				tones.Add(new KeyValuePair<float, Segment>(tone.x + tone.y + tone.z, there));
			}
		}

		const float UsualTone = 0.6f; // a little lighter than the one in the middle: the darkest ones are that painted shadow
		const float LightTone = 0.85f; // right next to the hatch most of the wall is in that shadow
		const float Facing = 0.5f; // how squarely a wall has to face along the join to count as the wall around a doorway

		// How far into the cabin the wall comes around a doorway, at most, out to "reach" from it: that's where a frame sits
		// "panel": the depth of the panel that closes the old hatch's place around the doorway, if there is one. Then the
		// frame stands on that, and on what wall there is right next to the doorway.
		static float WallFace(EndView view, DoorShape door, float reach, float panel = float.NaN)
		{
			List<Vector2> inner = door.Loop(FrameWide * 0.2f), outer = door.Loop(reach);
			float depth = float.IsNaN(panel) ? float.MaxValue : panel;
			int count = door.IsRound ? inner.Count : inner.Count - 1; // not along the sill
			for (int i = 0; i < count; ++i)
			{
				foreach (List<Vector2> loop in new[] { inner, outer })
				{
					Vector2 a = loop[i], b = loop[(i + 1) % loop.Count];
					for (int k = 0; k < 4; ++k)
					{
						Vector2 p = a + (b - a) * (k / 4f);
						if (float.IsNaN(panel)) { depth = Math.Min(depth, view.WallDepthAt(p.x, p.y)); continue; }
						float there = view.WallDepthNear(p.x, p.y);
						if (!float.IsNaN(there)) depth = Math.Min(depth, there);
					}
				}
			}
			return Math.Max(view.SliceDepth, depth);
		}

		// Returns nothing, and says why, if there's no room for one. "owner" is the cabin whose colour the passage gets.
		// "upA" and "upB" say which way is up in each cabin, seen along the join, or nothing if that isn't known. "isAcross":
		// the join goes through a floor.
		static Lining[] MakeDoorway(EndView a1, EndView b1, List<Piece> piecesA, List<Piece> piecesB, List<Segment> outlineA, List<Segment> outlineB, Vector2 upA, Vector2 upB, bool isAcross, int owner, out Opening shape, out DoorShape door, out string report)
		{
			shape = null;
			door = null;
			EndView[] views = { a1, b1 };
			FindWhatGoesThrough(0, a1, piecesA);
			FindWhatGoesThrough(1, b1, piecesB);

			// A doorway stands on the floor. Where the two cabins don't agree on which way is down it's tried both ways, and
			// if neither works, or nobody can say, or it goes through a floor, it's a round hole.
			bool isLevel = upA == Vector2.zero || upB == Vector2.zero || Vector2.Dot(upA, upB) > 0.98f;
			List<Vector2> ways = new List<Vector2>();
			if (!isAcross && upA != Vector2.zero) ways.Add(upA);
			if (!isAcross && upB != Vector2.zero && (upA == Vector2.zero || !isLevel)) ways.Add(upB);
			ways.Add(Vector2.zero);
			ClearSpace[] clear = null;
			float[] floors = null;
			foreach (Vector2 way in ways)
			{
				Vector2 up = way == Vector2.zero ? Vector2.up : way, right = new Vector2(up.y, -up.x);
				clear = new[] { FindClearSpace(0, a1, piecesA, up, right), FindClearSpace(1, b1, piecesB, up, right) };
				if (clear[0] == null || clear[1] == null) { report = "there's something right behind the door"; return null; }
				// only a cabin that has its floor this way round counts
				Segment[] under = new Segment[2];
				floors = new[] { way != Vector2.zero && (isLevel || way == upA) ? FloorOf(a1, piecesA, up, right, clear[0], out under[0]) : float.NaN, way != Vector2.zero && (isLevel || way == upB) ? FloorOf(b1, piecesB, up, right, clear[1], out under[1]) : float.NaN };
				float floor = float.IsNaN(floors[0]) ? floors[1] : float.IsNaN(floors[1]) ? floors[0] : Math.Max(floors[0], floors[1]);
				if (way != Vector2.zero && float.IsNaN(floor)) continue;
				DoorShape found = FindDoorway(clear[0], clear[1], up, right, floor);
				if (Debugging && (found != null || way == Vector2.zero))
				{
					bool[] both = found != null ? found.Cells : clear[0].ClearFrom(clear[0].Usual, false);
					if (found == null) { bool[] other = clear[1].ClearFrom(clear[1].Usual, false); for (int i = 0; i < both.Length; ++i) both[i] &= other[i]; }
					SketchCells("free", both, up, right);
					if (!float.IsNaN(floor)) Sketch("floor", -1.2f * right.x + floor * up.x, -1.2f * right.y + floor * up.y, 1.2f * right.x + floor * up.x, 1.2f * right.y + floor * up.y);
				}
				if (found == null || (door != null && found.Score <= door.Score)) continue;
				door = found;
				door.Clear = clear;
				door.Floors = floors;
				door.FloorLooks = under;
				if (isLevel) break;
			}
			if (door == null) { report = "there's no room for an opening beside what stands there"; return null; }
			clear = door.Clear;
			floors = door.Floors;
			List<Vector2> loop = door.Loop(), outer = door.Loop(FrameWide);
			shape = Opening.FromLoop(loop);
			if (shape == null) { report = "couldn't work out the shape"; return null; }
			if (Debugging) for (int i = 0; i < loop.Count; ++i) Sketch("door", loop[i].x, loop[i].y, loop[(i + 1) % loop.Count].x, loop[(i + 1) % loop.Count].y);
			report = door.IsRound ? "as a hole " + door.Width.ToString("0.00") + " across" : "as a doorway " + door.Width.ToString("0.00") + " x " + door.Height.ToString("0.00");
			if (door.IsTight) report += ", with things right behind it";
			if (door.CutFrom[0] != a1.SliceDepth || door.CutFrom[1] != b1.SliceDepth) report += ", cut from " + door.CutFrom[0].ToString("0.00") + " and " + door.CutFrom[1].ToString("0.00");
			door.Cells = null;
			door.Clear = null;

			Lining[] linings = { new Lining(), new Lining() };
			// Where the old hatch was bigger than the doorway, its hole in the wall would show beside the frame. That gets a
			// panel over it, in the wall's own colour. It lies on the wall right around where the hatch was: a hatch can sit
			// in a hollow of its own, and then the panel belongs on the bottom of that.
			float[] beyond = { a1.HatchBeyond(shape), b1.HatchBeyond(shape) }, face = new float[2], front = new float[2];
			float[] panelAt = { float.NaN, float.NaN };
			for (int side = 0; side < 2; ++side)
			{
				bool hasPanel = beyond[side] >= FrameWide - 0.01f;
				if (hasPanel) panelAt[side] = views[side].HatchEdgeDepth(shape) - 0.002f;
				face[side] = WallFace(views[side], door, hasPanel && !float.IsNaN(panelAt[side]) ? FrameWide : Math.Max(FrameWide, beyond[side] + 0.03f), panelAt[side]);
				if (hasPanel && float.IsNaN(panelAt[side])) panelAt[side] = face[side] - 0.002f; // (no wall there to go by)
				front[side] = (face[side] - FrameThick) * views[side].Outward; // where the frame's front is, along the join
			}

			// the passage: straight through from one frame to the other, in one plain colour, that of the smaller cabin's wall
			Segment[] wallLooks = { WallLook(0, a1, piecesA, door, shape) ?? PlainLook(outlineA, piecesA), WallLook(1, b1, piecesB, door, shape) ?? PlainLook(outlineB, piecesB) };
			Segment look = wallLooks[owner] ?? wallLooks[1 - owner];
			Lining passage = linings[look == null ? owner : look.Side];
			List<int> triangles = passage.TrianglesFor(look == null ? Lining.FrameLook : InOneColour(passage, look, look.Side == 0 ? piecesA : piecesB));
			Vector2 uv = look == null ? Vector2.zero : (look.UV0 + look.UV1) * 0.5f, light = look == null ? Vector2.zero : (look.Light0 + look.Light1) * 0.5f;
			Vector3 along = Vector3.forward, near = along * front[0], far = along * front[1];
			int sides = door.IsRound ? loop.Count : loop.Count - 1; // all but the sill
			for (int i = 0; i < sides; ++i)
			{
				Vector3 a = loop[i], b = loop[(i + 1) % loop.Count];
				Vector3 inwards = new Vector3(a.y - b.y, b.x - a.x, 0).normalized;
				Plate(passage, triangles, inwards, a + near, b + near, a + far, b + far, uv, uv, light, light);
				int first = passage.SolidPoints.Count; // what kerbals bump into
				passage.SolidPoints.AddRange(new[] { a + near - along * 0.01f, b + near - along * 0.01f, a + far + along * 0.01f, b + far + along * 0.01f });
				Lining.Quad(passage.SolidPoints, passage.SolidTriangles, first, inwards);
			}

			// a frame on each side, standing a little proud of the wall
			for (int side = 0; side < 2; ++side)
			{
				Lining lining = linings[side];
				List<int> trim = lining.TrianglesFor(Lining.FrameLook);
				float outward = views[side].Outward;
				Vector3 faces = new Vector3(0, 0, -outward), at = along * front[side];
				for (int i = 0; i < sides; ++i)
				{
					int j = (i + 1) % loop.Count;
					Vector3 a = loop[i], b = loop[j], c = outer[i], d = outer[j];
					Vector3 outwards = new Vector3(d.y - c.y, c.x - d.x, 0).normalized;
					Plate(lining, trim, faces, a + at, b + at, c + at, d + at, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
					// its outer side, back into the wall
					float least = float.IsNaN(panelAt[side]) ? float.MinValue : panelAt[side]; // (as far as the panel at least, if the frame stands on that)
					Vector3 back0 = along * ((Math.Max(views[side].WallDepthAt(c.x, c.y), least) + 0.04f) * outward), back1 = along * ((Math.Max(views[side].WallDepthAt(d.x, d.y), least) + 0.04f) * outward);
					Plate(lining, trim, outwards, c + at, d + at, c + back0, d + back1, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
				}
			}

			for (int side = 0; side < 2; ++side)
			{
				if (float.IsNaN(panelAt[side])) continue;
				Segment own = wallLooks[side];
				Lining lining = linings[side];
				List<int> panel = lining.TrianglesFor(own == null ? Lining.FrameLook : InOneColour(lining, own, side == 0 ? piecesA : piecesB));
				Vector2 ownUV = own == null ? Vector2.zero : (own.UV0 + own.UV1) * 0.5f, ownLight = own == null ? Vector2.zero : (own.Light0 + own.Light1) * 0.5f;
				List<Vector2> inner = door.Loop(FrameWide - 0.012f), wide = door.Loop(beyond[side] + 0.03f);
				Vector3 at = along * (panelAt[side] * views[side].Outward), faces = new Vector3(0, 0, -views[side].Outward);
				for (int i = 0; i < sides; ++i)
				{
					int j = (i + 1) % inner.Count;
					Plate(lining, panel, faces, (Vector3)inner[i] + at, (Vector3)inner[j] + at, (Vector3)wide[i] + at, (Vector3)wide[j] + at, ownUV, ownUV, ownLight, ownLight);
				}
				if (!door.IsRound)
				{
					// and below the sill, if the hatch went further down than the doorway does
					float lowest = views[side].HatchLowest(door.Up) - 0.03f;
					Vector3 from = door.Right * (door.From - beyond[side] - 0.03f), to = door.Right * (door.To + beyond[side] + 0.03f), high = door.Up * door.Sill, low = door.Up * lowest;
					if (lowest < door.Sill - 0.01f) Plate(lining, panel, faces, from + low + at, to + low + at, from + high + at, to + high + at, ownUV, ownUV, ownLight, ownLight);
				}
				report += ", hatch " + beyond[side].ToString("0.00") + " wider";
			}

			if (!door.IsRound) AddThreshold(linings, views, clear, door, front, floors, new[] { piecesA, piecesB });
			if (door.HasRamp[0] || door.HasRamp[1]) report += ", with a ramp";
			door.FloorLooks = null;
			CutDoorway(0, piecesA, shape, a1, door.CutFrom[0], door.IsTight);
			CutDoorway(1, piecesB, shape, b1, door.CutFrom[1], door.IsTight);
			return linings;
		}

		// What you walk on through a doorway: a plate from one cabin's floor to the other's. Where a floor is much lower than
		// the sill, a ramp goes down to it.
		// A cabin can have a step of its own along its wall, and then the doorway stands on that. Says how far into the cabin
		// the step goes, as a depth, or nothing if there's none.
		static float StepUnder(ClearSpace clear, DoorShape door, float cutFrom)
		{
			int size = ClearSpace.Size, row = ClearSpace.Index(door.Sill - 0.03f), from = ClearSpace.Index(door.From + 0.04f), to = ClearSpace.Index(door.To - 0.04f);
			float reach = float.NaN;
			for (int depth = 0; depth < clear.Roomy.Count; ++depth)
			{
				if (clear.Depths[depth] > cutFrom + 1e-4f || clear.Roomy[depth] == null) continue; // nearer the wall than the cut: that's gone
				int inTheWay = 0;
				for (int column = from; column <= to; ++column) if (!clear.Roomy[depth][row * size + column]) ++inTheWay;
				if (inTheWay * 2 < to - from + 1) break;
				reach = clear.Depths[depth] - ClearSpace.Each;
			}
			return reach;
		}

		static void AddThreshold(Lining[] linings, EndView[] views, ClearSpace[] clear, DoorShape door, float[] front, float[] floors, List<Piece>[] pieces)
		{
			const float Onto = 0.08f, Slope = 2.6f, Shortest = 0.25f, Longest = 0.6f, Under = 0.012f;
			Vector3 up = door.Up, right = door.Right, along = Vector3.forward;
			Vector3 from = right * door.From + up * door.Sill, to = right * door.To + up * door.Sill;
			float[] seen = new float[2], solid = new float[2]; // where it ends in each cabin, along the join: what you see of it, and what's under your feet
			for (int side = 0; side < 2; ++side)
			{
				float outward = views[side].Outward, floor = float.IsNaN(floors[side]) ? door.Sill - Lip : floors[side];
				door.Rise[side] = door.Sill - floor;
				door.HasRamp[side] = door.Rise[side] > Steepest;
				// a ramp starts at the wall, or where the cabin's own step ends
				float step = door.HasRamp[side] ? StepUnder(clear[side], door, door.CutFrom[side]) : float.NaN, top = float.IsNaN(step) ? front[side] : Math.Min(front[side] * outward, step) * outward;
				seen[side] = door.HasRamp[side] ? top : front[side] - outward * Onto;
				// (under your feet it reaches well into the cabin: some floors stop short of the wall)
				solid[side] = door.HasRamp[side] ? top : (Math.Min(door.CutFrom[side] - (door.IsTight ? TightSolid : LooseSolid), views[side].SliceDepth - 0.1f) - 0.02f) * outward;
			}
			Lining lining = linings[0];
			List<int> plate = lining.TrianglesFor(Lining.FrameLook);
			Plate(lining, plate, up, from + along * seen[0], to + along * seen[0], from + along * seen[1], to + along * seen[1], Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
			int first = lining.SolidPoints.Count;
			lining.SolidPoints.AddRange(new[] { from + along * solid[0], to + along * solid[0], from + along * solid[1], to + along * solid[1] });
			Lining.Quad(lining.SolidPoints, lining.SolidTriangles, first, up);

			for (int side = 0; side < 2; ++side)
			{
				float outward = views[side].Outward;
				Vector3 into = along * -outward, down = up * -(door.Rise[side] + Under), end = along * seen[side];
				lining = linings[side];
				plate = lining.TrianglesFor(Lining.FrameLook);
				if (!door.HasRamp[side])
				{
					// its end, down to the floor, and the two sides of the bit that lies in the cabin
					Plate(lining, plate, into, from + end, to + end, from + end + down, to + end + down, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
					Vector3 wall = along * front[side];
					Plate(lining, plate, -right, from + wall, from + end, from + wall + down, from + end + down, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
					Plate(lining, plate, right, to + wall, to + end, to + wall + down, to + end + down, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
					continue;
				}
				// a ramp is part of the floor it leads down to, so it gets that floor's colour
				Segment floorLook = door.FloorLooks == null ? null : door.FloorLooks[side];
				Vector2 uv = Vector2.zero, light = Vector2.zero;
				if (floorLook != null) { plate = lining.TrianglesFor(InOneColour(lining, floorLook, pieces[side])); uv = floorLook.UV0; light = floorLook.Light0; }
				float length = Math.Max(Shortest, Math.Min(Longest, door.Rise[side] * Slope));
				Vector3 foot = end + into * length + up * -(door.Rise[side] - Lip), slope = (up * length + into * door.Rise[side]).normalized;
				Plate(lining, plate, slope, from + end, to + end, from + foot, to + foot, uv, uv, light, light);
				first = lining.SolidPoints.Count;
				lining.SolidPoints.AddRange(new[] { from + end, to + end, from + foot + into * 0.03f, to + foot + into * 0.03f });
				Lining.Quad(lining.SolidPoints, lining.SolidTriangles, first, slope);
				// its two sides are triangles
				foreach (Vector3 edge in new[] { from, to })
				{
					Vector3 faces = edge == from ? -right : right;
					int corner = lining.Points.Count;
					lining.Points.AddRange(new[] { edge + end, edge + foot, edge + end + down, edge + foot + up * -Under });
					for (int i = 0; i < 4; ++i) { lining.Normals.Add(faces); lining.UV.Add(uv); lining.Light.Add(light); }
					Lining.Quad(lining.Points, plate, corner, faces);
				}
			}
		}

		const float LooseSolid = 0.1f, TightSolid = 0.04f; // how far in front of the cut what kerbals bump into goes as well

		// Takes the doorway out of a cabin's wall from a depth on, and with it the loose things that were on that bit of wall
		// or in the way through. "isTight": something stands right behind it, and that should stay solid.
		static void CutDoorway(int side, List<Piece> pieces, Opening shape, EndView view, float depth, bool isTight)
		{
			const float Passage = 0.45f; // how far into the cabin the way through has to be clear
			FindWhatGoesThrough(side, view, pieces);
			foreach (Piece piece in pieces)
			{
				Prop prop = piece.Prop;
				if (prop == null || prop.IsRemoved || prop.IsHatch || prop.IsFurniture) continue;
				float deepest = Math.Min(prop.Low.z * view.Outward, prop.High.z * view.Outward), furthest = Math.Max(prop.Low.z * view.Outward, prop.High.z * view.Outward);
				float nearest = float.MaxValue; // how far it is from the doorway at its closest
				for (int i = 0; i < 9; ++i)
				{
					float x = prop.Low.x + (prop.High.x - prop.Low.x) * (i % 3) * 0.5f, y = prop.Low.y + (prop.High.y - prop.Low.y) * (i / 3) * 0.5f;
					nearest = Math.Min(nearest, shape.DistanceAt(x, y));
				}
				bool onWall = deepest > Math.Min(depth, view.WallStart) - WallMounted && nearest < FrameWide;
				bool inTheWay = furthest > Math.Min(depth, view.SliceDepth) - Passage && nearest < -0.02f;
				prop.IsRemoved = onWall || inTheWay;
			}
			CutPieces(pieces, shape, view.Outward, depth, 0.0015f, null, isTight ? TightSolid : LooseSolid);
		}

		// For testing: draws a grid of cells
		static void SketchCells(string layer, bool[] cells, Vector2 up, Vector2 right)
		{
			System.Text.StringBuilder text = new System.Text.StringBuilder();
			for (int row = 0; row < ClearSpace.Size; row += 2)
			{
				int from = -1;
				for (int column = 0; column <= ClearSpace.Size; ++column)
				{
					bool isOn = column < ClearSpace.Size && cells[row * ClearSpace.Size + column];
					if (isOn && from < 0) from = column;
					if (isOn || from < 0) continue;
					Vector2 a = right * (ClearSpace.At(from) - ClearSpace.Step / 2) + up * ClearSpace.At(row), b = right * (ClearSpace.At(column - 1) + ClearSpace.Step / 2) + up * ClearSpace.At(row);
					text.Append("@ ").Append(layer).Append(' ').Append(a.x.ToString("0.000")).Append(' ').Append(a.y.ToString("0.000")).Append(' ').Append(b.x.ToString("0.000")).Append(' ').Append(b.y.ToString("0.000")).Append('\n');
					from = -1;
				}
			}
			DebugText += text.ToString();
		}
	}
}
