// The surface that runs at a slant from one cabin to another (see Taper.cs) used to be painted like one of the two, with a hard
// edge where the other one starts. This paints it by itself instead: at each end it's the mirror image of the cabin that's
// there, so everything on the wall carries on, and in between one goes over into the other. The way it catches the light does
// the same.
//
// Padding is different: that carries on from one cabin, all the way to where the other one starts, with the dark strip along its
// top. The Mk2 cabins have a last piece near the hatch without that strip, so there the paint goes over the cabin's own wall too,
// up to where the strip starts.
//
// Trace works out where on both cabins' textures every spot comes from, Bake puts the colours together. Both run in the
// background, with only plain numbers.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA
{
	// What a cabin's material looks like, copied from the graphics card
	class Sheet
	{
		public Picture Main, Light; // the second one is painted-on lighting, or null
		public Vector3 Tint = Vector3.one, Lamp1, Lamp2; // what the red and the green in there stand for
		public float Shade; // how much the alpha in there darkens corners
		public Vector3 Glow(Vector2 uv) { Vector3 on = Light.Smooth(uv); return Lamp1 * on.x + Lamp2 * on.y; }
	}

	// Goes on the surface that's painted, so the paint is thrown away with it
	class Paint : MonoBehaviour
	{
		public List<UnityEngine.Object> Made;

		void OnDestroy()
		{
			if (Made != null) foreach (UnityEngine.Object made in Made) UnityEngine.Object.Destroy(made);
		}
	}

	class Fade
	{
		const float Step = 0.025f; // between two looks at the cabin's outline, going in
		const float Pixel = 0.003f; // metres
		const int Rows = 256, Widest = 2048, Edge = 2; // a few spare columns around each panel, so its neighbours don't shine through
		const float Deepest = 1; // how far into the cabins it looks for padding
		const float Shortest = 0.05f; // less than this isn't worth mirroring

		struct Spot { public Vector2 At, Face, UV, Inwards, Light; public Vector3 Normal; public int Look; public bool IsThere, RunsOn; }

		// One line across the joint, from one cabin to the other
		class Column
		{
			public Vector2[] At = new Vector2[2];
			public Vector3[] Normal = new Vector3[2];
			public Spot[][] Spots = new Spot[2][]; // by side, then by how far into the cabin
			public int[] Reach = new int[2]; // steps
			public float[] Turn = new float[2]; // where it turns around, in metres
			public float Length;
			public int Panel;
			public Padding Padding; // null if there's none
			public float Over(int side) { return Padding == null ? 0 : Padding.Over[side]; }
			public float Whole { get { return Over(0) + Length + Over(1); } }
		}

		class Padding
		{
			public int Side; // the cabin it carries on from
			public float Start, Long; // how far into that cabin the piece is that gets repeated, and its length
			public readonly float[] Over = new float[2]; // how much of each cabin's own wall gets painted over
		}

		public readonly HashSet<int>[] Looks = { new HashSet<int>(), new HashSet<int>() }; // the materials it needs, by side
		readonly List<Column> columns = new List<Column>();
		int[] firsts, lasts; // of each panel, without the spare ones
		Vector3[][] ribs; // where a panel starts, on both sides: how it catches the light if that's in line with the one before it
		public int Width { get { return columns.Count; } }
		public int Height { get { return Rows; } }
		public Color32[] Colours, Glow; // filled in by Bake. There's no glow if neither cabin has its lighting painted on.

		// For the panels of a taper. "slice" gives the outline of one of the cabins at some distance into it. Null if there's nothing to go by.
		public static Fade Trace(Vector3[][] panels, Vector2[][] inwards, Func<int, float, List<Segment>> slice, Func<int, int, Picture> pictureOf)
		{
			Fade fade = new Fade { firsts = new int[panels.Length], lasts = new int[panels.Length] };
			float longest = 0, around = 0;
			foreach (Vector3[] p in panels)
			{
				longest = Math.Max(longest, Math.Max((p[2] - p[0]).magnitude, (p[3] - p[1]).magnitude));
				around += Wide(p);
			}
			int mirrored = Math.Max(2, (int)Math.Ceiling(longest / Step) + 1), steps = Math.Max(mirrored, (int)Math.Ceiling(Deepest / Step));
			List<Segment>[][] slices = new List<Segment>[2][];
			for (int side = 0; side < 2; ++side)
			{
				slices[side] = new List<Segment>[steps + 1];
				for (int k = 0; k <= steps; ++k) slices[side][k] = slice(side, k * Step);
			}
			float pixel = Math.Max(Pixel, around / (Widest - panels.Length * (2 * Edge + 3)));
			for (int i = 0; i < panels.Length; ++i)
			{
				int wide = Math.Max(2, (int)Math.Ceiling(Wide(panels[i]) / pixel)), first = fade.columns.Count;
				fade.firsts[i] = first + Edge;
				fade.lasts[i] = first + Edge + wide - 1;
				for (int j = -Edge; j < wide + Edge; ++j)
				{
					float across = Math.Max(0, Math.Min(1, j / (float)(wide - 1)));
					if (j < 0 || j >= wide) { if (j < 0) fade.columns.Add(null); else fade.columns.Add(fade.columns[first + Edge + wide - 1]); continue; }
					Column column = new Column { Panel = i };
					Vector3 a = panels[i][0] + (panels[i][1] - panels[i][0]) * across, b = panels[i][2] + (panels[i][3] - panels[i][2]) * across;
					column.Length = (b - a).magnitude;
					column.At[0] = a;
					column.At[1] = b;
					for (int side = 0; side < 2; ++side) if (!Follow(column, side, inwards[i][side], slices[side], mirrored)) return null;
					fade.columns.Add(column);
				}
				for (int j = 0; j < Edge; ++j) fade.columns[first + j] = fade.columns[first + Edge];
			}
			fade.FindPadding(panels, pictureOf);
			fade.Even(pixel);
			fade.SmoothRibs(panels.Length);
			foreach (Column column in fade.columns) for (int side = 0; side < 2; ++side) for (int k = 0; k <= column.Reach[side]; ++k) fade.Looks[side].Add(column.Spots[side][k].Look);
			foreach (Column column in fade.columns)
			{
				if (column.Padding == null) continue;
				foreach (Spot spot in column.Spots[column.Padding.Side]) if (spot.IsThere) fade.Looks[column.Padding.Side].Add(spot.Look);
			}
			return fade;
		}

		static float Wide(Vector3[] p) { return Math.Max((p[1] - p[0]).magnitude, (p[3] - p[2]).magnitude); }

		// Goes along the cabin's own surface, away from the joint
		static bool Follow(Column column, int side, Vector2 inwards, List<Segment>[] slices, int mirrored)
		{
			Spot[] spots = column.Spots[side] = new Spot[slices.Length];
			Vector2 at = column.At[side];
			bool same = true;
			for (int k = 0; k < slices.Length; ++k)
			{
				Segment line = Nearest(slices[k], at, inwards, k == 0 ? 0.08f : 0.03f, 0.6f);
				if (line == null && k == 0) line = Nearest(slices[k], at, inwards, 0.5f, 0.2f) ?? Nearest(slices[k], at, inwards, 9, -2);
				if (line == null) break;
				float t = Along(line, at);
				Spot spot = new Spot { IsThere = true, Look = line.Look, UV = line.UV0 + (line.UV1 - line.UV0) * t, Inwards = line.UVInwards, Light = line.LightAt(t), Face = new Vector2(line.FaceX, line.FaceY) };
				Vector3 normal = line.Normal0 + (line.Normal1 - line.Normal0) * t;
				spot.Normal = normal.sqrMagnitude < 1e-6f ? new Vector3(line.FaceX, line.FaceY, 0) : normal.normalized;
				if (k == 0) column.Normal[side] = spot.Normal;
				else
				{
					// a jump in the texture is where something else starts, a window for instance
					Vector2 off = spot.UV - (spots[k - 1].UV + spots[k - 1].Inwards * Step);
					if (spot.Look != spots[k - 1].Look || Math.Abs(off.x) + Math.Abs(off.y) > 0.012f) same = false;
					else spots[k - 1].RunsOn = true;
					if (same && k <= mirrored) column.Reach[side] = k;
				}
				at = new Vector2(line.X0 + (line.X1 - line.X0) * t, line.Y0 + (line.Y1 - line.Y0) * t);
				spot.At = at;
				spots[k] = spot;
			}
			return spots[0].IsThere;
		}

		static Segment Nearest(List<Segment> outline, Vector2 at, Vector2 inwards, float within, float alike)
		{
			Segment best = null;
			float least = within;
			foreach (Segment s in outline)
			{
				if (s.Look < 0 || s.FaceX * inwards.x + s.FaceY * inwards.y < alike) continue;
				float distance = s.DistanceTo(at.x, at.y);
				if (distance < least) { least = distance; best = s; }
			}
			return best;
		}

		static float Along(Segment line, Vector2 at)
		{
			float dx = line.X1 - line.X0, dy = line.Y1 - line.Y0, length = dx * dx + dy * dy;
			return length < 1e-12f ? 0 : Math.Max(0, Math.Min(1, ((at.x - line.X0) * dx + (at.y - line.Y0) * dy) / length));
		}

		// Columns next to each other have to turn around at about the same place, or it would look torn
		void Even(float pixel)
		{
			int count = columns.Count, near = Math.Max(1, (int)(0.02f / pixel));
			for (int side = 0; side < 2; ++side)
			{
				bool[] joined = new bool[count]; // to the one before it
				float[] turn = new float[count];
				for (int i = 0; i < count; ++i)
				{
					joined[i] = RunsOn(columns[(i + count - 1) % count].Spots[side][0], columns[i].Spots[side][0]);
					turn[i] = columns[i].Reach[side] * Step;
				}
				// the odd one that stops early only counts for itself
				turn = Spread(Spread(turn, joined, near, true), joined, near, false);
				for (int pass = 0; pass < 2; ++pass)
				{
					for (int n = 0; n < 2 * count; ++n)
					{
						int i = n % count, last = (i + count - 1) % count;
						if (joined[i]) turn[i] = Math.Min(turn[i], turn[last] + pixel);
					}
					for (int n = 2 * count - 1; n >= 0; --n)
					{
						int i = n % count, next = (i + 1) % count;
						if (joined[next]) turn[i] = Math.Min(turn[i], turn[next] + pixel);
					}
				}
				for (int i = 0; i < count; ++i) columns[i].Turn[side] = Math.Min(turn[i], columns[i].Reach[side] * Step);
			}
		}

		// The highest or the lowest of everything nearby
		static float[] Spread(float[] from, bool[] joined, int near, bool highest)
		{
			int count = from.Length;
			float[] to = new float[count];
			for (int i = 0; i < count; ++i)
			{
				float best = from[i];
				for (int n = 1, k = i; n <= near && joined[k]; ++n) { k = (k + count - 1) % count; best = highest ? Math.Max(best, from[k]) : Math.Min(best, from[k]); }
				for (int n = 1, k = (i + 1) % count; n <= near && joined[k]; ++n, k = (k + 1) % count) best = highest ? Math.Max(best, from[k]) : Math.Min(best, from[k]);
				to[i] = best;
			}
			return to;
		}

		// ---- padding ----

		// One flat wall of a cabin. It can be several panels, if the other cabin has a corner there.
		class Wall
		{
			public readonly List<Column> Columns = new List<Column>(); // evenly spread, as far as this cabin goes
			public float Start = -1, Long; // of the piece with the strip, going into the cabin
			public bool OnTop; // or the other way round, depending on the side
		}

		public int Padded { get; private set; } // panels

		void FindPadding(Vector3[][] panels, Func<int, int, Picture> pictureOf)
		{
			Wall[][] walls = { WallsOf(panels, 0), WallsOf(panels, 1) };
			for (int side = 0; side < 2; ++side)
			{
				HashSet<Wall> seen = new HashSet<Wall>();
				foreach (Wall wall in walls[side]) if (wall != null && seen.Add(wall)) FindStrip(wall, side, pictureOf);
			}
			for (int panel = 0; panel < panels.Length; ++panel)
			{
				Wall a = walls[0][panel], b = walls[1][panel];
				bool hasA = a != null && a.Start >= 0, hasB = b != null && b.Start >= 0;
				if (!hasA && !hasB) continue;
				int best = hasA && (!hasB || a.Long > b.Long) ? 0 : 1;
				Wall from = best == 0 ? a : b;
				if (from.Long < 0.4f) continue;
				Padding padding = new Padding { Side = best, Start = from.Start, Long = from.Long };
				padding.Over[best] = from.Start;
				if (hasA && hasB && a.OnTop == b.OnTop) padding.Over[1 - best] = (best == 0 ? b : a).Start;
				for (int i = firsts[panel] - Edge; i <= lasts[panel] + Edge; ++i) columns[i].Padding = padding;
				++Padded;
			}
		}

		// By panel, null for the ones that are only a point on this side
		Wall[] WallsOf(Vector3[][] panels, int side)
		{
			const float Point = 0.004f, Straight = 0.998f, Apart = 0.004f;
			int count = panels.Length;
			Wall[] walls = new Wall[count];
			Vector2[] along = Array.ConvertAll(panels, p => (Vector2)(p[side * 2 + 1] - p[side * 2]));
			Func<int, int, bool> inLine = (i, j) => Vector2.Dot(along[i].normalized, along[j].normalized) > Straight;
			List<int> wide = new List<int>();
			for (int i = 0; i < count; ++i) if (along[i].magnitude > Point) wide.Add(i);
			if (wide.Count < 3) return walls;
			int first = 0;
			while (first < wide.Count && inLine(wide[(first + wide.Count - 1) % wide.Count], wide[first])) ++first; // start at a corner
			Wall wall = null;
			for (int n = 0; n < wide.Count; ++n)
			{
				int panel = wide[(first + n) % wide.Count], before = wide[(first + n + wide.Count - 1) % wide.Count];
				if (wall == null || !inLine(before, panel)) wall = new Wall();
				else for (int i = (before + 1) % count; i != panel; i = (i + 1) % count) walls[i] = wall; // a point in the middle of it
				walls[panel] = wall;
				int steps = Math.Max(1, (int)(along[panel].magnitude / Apart));
				for (int i = 0; i < steps; ++i) wall.Columns.Add(ColumnAt(panel, (i + 0.5f) / steps));
			}
			return walls;
		}

		static void FindStrip(Wall wall, int side, Func<int, int, Picture> pictureOf)
		{
			const float Furthest = 0.35f, Blue = 0.01f, Shortest = 0.12f;
			if (wall.Columns.Count < 25) return;
			float sum = 0;
			int count = 0;
			for (float into = 0.01f; into < 0.6f; into += 0.02f)
			{
				for (float across = 0.2f; across < 0.8f; across += 0.03f)
				{
					Vector3 c;
					if (!ColourAt(wall, side, across, into, pictureOf, out c)) continue;
					sum += Math.Max(0, c.z - c.x);
					++count;
				}
			}
			if (count < 100 || sum / count < Blue) return; // it has blue patches all over
			for (int end = 0; end < 2; ++end)
			{
				// the strip is along one of its edges
				float from = -1, to = 0;
				for (float into = 0; into < Deepest - Step; into += 0.004f)
				{
					if (IsStrip(wall, side, end == 1, into, pictureOf)) { if (from < 0) from = into; to = into; }
					else if (from >= 0 && to - from >= Shortest) break;
					else from = -1;
				}
				if (from < 0 || to - from < Shortest || from > Furthest) continue;
				wall.Start = from;
				wall.Long = to - from;
				wall.OnTop = end == 1;
				return;
			}
		}

		static bool IsStrip(Wall wall, int side, bool onTop, float into, Func<int, int, Picture> pictureOf)
		{
			const float Darker = 0.65f;
			float strip = 0, rest = 0;
			for (int i = 0; i < 6; ++i)
			{
				Vector3 a, b;
				float across = 0.08f + 0.02f * i, middle = 0.35f + 0.06f * i;
				if (!ColourAt(wall, side, onTop ? 1 - across : across, into, pictureOf, out a) || !ColourAt(wall, side, onTop ? 1 - middle : middle, into, pictureOf, out b)) return false;
				strip += a.x + a.y;
				rest += b.x + b.y;
			}
			return strip < rest * Darker;
		}

		static bool ColourAt(Wall wall, int side, float across, float into, Func<int, int, Picture> pictureOf, out Vector3 colour)
		{
			colour = Vector3.zero;
			Vector2 uv, light;
			int look = Look(wall.Columns[(int)(across * wall.Columns.Count)].Spots[side], into, out uv, out light);
			Picture picture = look < 0 ? null : pictureOf(side, look);
			if (picture == null) return false;
			colour = picture.Smooth(uv);
			return true;
		}

		Column ColumnAt(int panel, float across) { return columns[(int)Math.Round(firsts[panel] + across * (lasts[panel] - firsts[panel]))]; }

		// Where some place in the cabin is on its texture. The material, or -1 if there's nothing.
		static int Look(Spot[] spots, float into, out Vector2 uv, out Vector2 light)
		{
			int k = Math.Max(0, Math.Min(spots.Length - 2, (int)(into / Step)));
			float rest = into / Step - k;
			Spot a = spots[k], b = spots[k + 1];
			if (a.RunsOn)
			{
				uv = a.UV + (b.UV - a.UV) * rest;
				light = a.Light + (b.Light - a.Light) * rest;
				return a.Look;
			}
			bool first = a.IsThere && (rest < 0.5f || !b.IsThere);
			Spot spot = first ? a : b;
			uv = spot.UV + spot.Inwards * ((first ? rest : rest - 1) * Step);
			light = spot.Light;
			return spot.IsThere ? spot.Look : -1;
		}

		// "along" goes from where the paint starts to where it ends
		static void PaddingColour(Column column, float along, Dictionary<int, Sheet> sheets, out Vector3 main, out Vector3 glow)
		{
			Padding padding = column.Padding;
			float far = (padding.Side == 0 ? along : column.Whole - along) % (2 * padding.Long);
			Vector2 uv, light;
			int look = Look(column.Spots[padding.Side], padding.Start + (far > padding.Long ? 2 * padding.Long - far : far), out uv, out light);
			main = glow = Vector3.zero;
			if (look >= 0) Read(sheets[look], uv, light, out main, out glow);
		}

		static bool RunsOn(Spot a, Spot b) { return a.Look == b.Look && Math.Abs(a.UV.x - b.UV.x) + Math.Abs(a.UV.y - b.UV.y) < 0.02f; }

		public void Bake(Func<int, int, Sheet> sheetOf)
		{
			int width = Width;
			Dictionary<int, Sheet>[] sheets = { new Dictionary<int, Sheet>(), new Dictionary<int, Sheet>() };
			bool glows = false;
			for (int side = 0; side < 2; ++side)
			{
				foreach (int look in Looks[side])
				{
					Sheet sheet = sheetOf(side, look);
					sheets[side].Add(look, sheet);
					glows |= sheet.Light != null;
				}
			}
			Colours = new Color32[width * Rows];
			if (glows) Glow = new Color32[width * Rows];
			Vector3[][] main = { new Vector3[Rows], new Vector3[Rows] }, glow = { new Vector3[Rows], new Vector3[Rows] };
			Column before = null;
			for (int x = 0; x < width; ++x)
			{
				Column column = columns[x];
				if (column == before)
				{
					for (int y = 0; y < Rows; ++y)
					{
						Colours[y * width + x] = Colours[y * width + x - 1];
						if (glows) Glow[y * width + x] = Glow[y * width + x - 1];
					}
					continue;
				}
				before = column;
				if (column.Padding != null)
				{
					for (int y = 0; y < Rows; ++y)
					{
						Vector3 c, g;
						PaddingColour(column, y / (Rows - 1f) * column.Whole, sheets[column.Padding.Side], out c, out g);
						Colours[y * width + x] = Pixels(c);
						if (glows) Glow[y * width + x] = Pixels(g);
					}
					continue;
				}
				for (int side = 0; side < 2; ++side)
				{
					for (int y = 0; y < Rows; ++y)
					{
						float far = y / (Rows - 1f);
						Colour(column, side, (side == 0 ? far : 1 - far) * column.Length, sheets[side], out main[side][y], out glow[side][y]);
					}
				}
				for (int side = 0; side < 2; ++side) DropSpot(main[side], side == 1, column.Length);
				Mix(main, Colours, x, width, column.Length);
				if (glows) Mix(glow, Glow, x, width, column.Length);
			}
		}

		static void Colour(Column column, int side, float distance, Dictionary<int, Sheet> sheets, out Vector3 main, out Vector3 glow)
		{
			Spot[] spots = column.Spots[side];
			int reach = column.Reach[side];
			float into = 0, all = column.Turn[side];
			if (all > Shortest)
			{
				into = distance % (2 * all);
				if (into > all) into = 2 * all - into;
				into *= Math.Min(1, all / Shortest - 1);
			}
			int k = Math.Min((int)(into / Step), Math.Max(0, reach - 1));
			float rest = into / Step - k;
			Spot spot = spots[k];
			Vector2 uv = spot.UV, light = spot.Light;
			if (rest > 0 && spot.RunsOn)
			{
				uv += (spots[k + 1].UV - uv) * rest;
				light += (spots[k + 1].Light - light) * rest;
			}
			Read(sheets[spot.Look], uv, light, out main, out glow);
		}

		static void Read(Sheet sheet, Vector2 uv, Vector2 light, out Vector3 main, out Vector3 glow)
		{
			main = Vector3.Scale(sheet.Main.Smooth(uv), sheet.Tint);
			glow = Vector3.zero;
			if (sheet.Light == null) return;
			glow = Vector3.Scale(main, sheet.Glow(light));
			if (sheet.Shade > 0) main = main * (float)Math.Pow(sheet.Light.SmoothAlpha(light), sheet.Shade);
		}

		// A dark spot, from the foot of a handle for instance, belongs to something that's there only once. Its mirror image doesn't.
		static void DropSpot(Vector3[] line, bool startsAtEnd, float length)
		{
			const float Dark = 0.6f, Around = 0.72f, Smallest = 0.005f, Largest = 0.07f, Soft = 0.012f; // metres
			float[] light = Array.ConvertAll(line, c => c.x + c.y + c.z), sorted = (float[])light.Clone();
			Array.Sort(sorted);
			float usual = sorted[Rows * 2 / 3], row = length / Rows;
			for (int from = 1; from < Rows - 1; ++from)
			{
				if (light[from] > usual * Around) continue;
				int to = from;
				float darkest = light[from];
				while (to < Rows - 1 && light[to + 1] <= usual * Around) darkest = Math.Min(darkest, light[++to]);
				float size = (to - from + 1) * row;
				bool real = startsAtEnd ? to >= Rows - 2 : from <= 1; // it's cut in half by the edge, so this has to match
				if (!real && darkest < usual * Dark && size > Smallest && size < Largest && to < Rows - 1)
				{
					int first = Math.Max(0, from - (int)(Soft / row)), last = Math.Min(Rows - 1, to + (int)(Soft / row));
					Vector3 a = line[first], b = line[last];
					for (int i = first; i <= last; ++i) line[i] = a + (b - a) * ((i - first) / (float)(last - first));
				}
				from = to;
			}
		}

		// The overall colour goes over slowly, all the way. Patterns do it in the middle, over a shorter bit, or you'd see both for too long.
		static void Mix(Vector3[][] sides, Color32[] into, int x, int width, float length)
		{
			int around = Math.Max(1, (int)(0.07f / Math.Max(length, 0.01f) * Rows));
			Vector3[] slowA = Blur(sides[0], around), slowB = Blur(sides[1], around);
			for (int y = 0; y < Rows; ++y)
			{
				float far = y / (Rows - 1f), slow = Ease(far), fast = Ease((far - 0.5f) * 2.4f + 0.5f);
				Vector3 c = slowA[y] * (1 - slow) + slowB[y] * slow + (sides[0][y] - slowA[y]) * (1 - fast) + (sides[1][y] - slowB[y]) * fast;
				into[y * width + x] = Pixels(c);
			}
		}

		static Color32 Pixels(Vector3 c) { return new Color32(Byte(c.x), Byte(c.y), Byte(c.z), 0); } // no alpha: that's shine for some shaders
		static byte Byte(float value) { return (byte)Math.Max(0, Math.Min(255, value * 255 + 0.5f)); }
		static float Ease(float t) { t = Math.Max(0, Math.Min(1, t)); return t * t * (3 - 2 * t); }

		static Vector3[] Blur(Vector3[] line, int around)
		{
			Vector3[] result = line;
			for (int pass = 0; pass < 2; ++pass)
			{
				Vector3[] from = result;
				result = new Vector3[from.Length];
				Vector3 sum = Vector3.zero;
				for (int i = -around; i <= around; ++i) sum += from[Mirror(i, from.Length)];
				for (int i = 0; i < from.Length; ++i)
				{
					result[i] = sum * (1f / (2 * around + 1));
					sum += from[Mirror(i + around + 1, from.Length)] - from[Mirror(i - around, from.Length)];
				}
			}
			return result;
		}

		static int Mirror(int i, int length)
		{
			int whole = 2 * (length - 1);
			i = ((i % whole) + whole) % whole;
			return i < length ? i : whole - i;
		}

		// ---- the surface itself ----

		// Where a panel is on the picture, and how it catches the light there
		public void Corner(int panel, float across, float far, out Vector2 uv, out Vector3 normal)
		{
			Column column = ColumnAt(panel, across);
			uv = PlaceOf(panel, across, (column.Over(0) + far * column.Length) / column.Whole);
			float turn = Ease(far);
			normal = (NormalAt(panel, across, 0) * (1 - turn) + NormalAt(panel, across, 1) * turn).normalized;
		}

		Vector2 PlaceOf(int panel, float across, float share)
		{
			int first = firsts[panel], last = lasts[panel];
			return new Vector2((first + (last - first) * across + 0.5f) / Width, (0.5f + share * (Rows - 1)) / Rows);
		}

		// How far a panel's paint goes on over the cabin's own wall
		public float Over(int panel, int side) { return columns[firsts[panel]].Over(side); }

		// The same as Corner, for a place on that wall
		public void OnWall(int panel, float across, int side, float into, out Vector2 at, out Vector2 face, out Vector2 uv, out Vector3 normal)
		{
			Column column = ColumnAt(panel, across);
			uv = PlaceOf(panel, across, (side == 0 ? column.Over(0) - into : column.Over(0) + column.Length + into) / column.Whole);
			Spot[] spots = column.Spots[side];
			int k = Math.Min(spots.Length - 2, (int)(into / Step));
			Spot a = spots[k], b = spots[k + 1].IsThere ? spots[k + 1] : a;
			float rest = into / Step - k;
			at = a.At + (b.At - a.At) * rest;
			face = a.Face;
			normal = (a.Normal + (b.Normal - a.Normal) * rest).normalized;
		}

		Vector3 NormalAt(int panel, float across, int side)
		{
			int next = (panel + 1) % firsts.Length;
			if (across < 1e-4f && ribs[side][panel] != Vector3.zero) return ribs[side][panel];
			if (across > 1 - 1e-4f && ribs[side][next] != Vector3.zero) return ribs[side][next];
			return columns[(int)Math.Round(firsts[panel] + (0.02f + 0.96f * across) * (lasts[panel] - firsts[panel]))].Normal[side];
		}

		// Two panels that are nearly in line would show a crease between them
		void SmoothRibs(int count)
		{
			const float InLine = 0.8f;
			ribs = new[] { new Vector3[count], new Vector3[count] };
			Vector3[][] found = { new Vector3[count], new Vector3[count] };
			for (int side = 0; side < 2; ++side)
			{
				for (int i = 0; i < count; ++i)
				{
					Vector3 before = NormalAt((i + count - 1) % count, 1, side), after = NormalAt(i, 0, side);
					if (Vector3.Dot(before, after) > InLine) found[side][i] = (before + after).normalized;
				}
			}
			ribs = found;
		}
	}
}
