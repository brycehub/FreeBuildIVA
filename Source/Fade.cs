// The surface that runs at a slant from one cabin to another (see Taper.cs) used to be painted like one of the two, with a hard
// edge where the other one starts. This paints it by itself instead: at each end it's the mirror image of the cabin that's
// there, so everything on the wall carries on, and in between one goes over into the other. The way it catches the light does
// the same.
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
		const int Rows = 160, Widest = 2048, Edge = 2; // a few spare columns around each panel, so its neighbours don't shine through
		const float Shortest = 0.05f; // less than this isn't worth mirroring

		struct Spot { public Vector2 UV, Inwards, Light; public int Look; public bool IsThere, RunsOn; }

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
		}

		public readonly HashSet<int>[] Looks = { new HashSet<int>(), new HashSet<int>() }; // the materials it needs, by side
		readonly List<Column> columns = new List<Column>();
		int[] firsts, lasts; // of each panel, without the spare ones
		Vector3[][] ribs; // where a panel starts, on both sides: how it catches the light if that's in line with the one before it
		public int Width { get { return columns.Count; } }
		public int Height { get { return Rows; } }
		public Color32[] Colours, Glow; // filled in by Bake. There's no glow if neither cabin has its lighting painted on.

		// For the panels of a taper. "slice" gives the outline of one of the cabins at some distance into it. Null if there's nothing to go by.
		public static Fade Trace(Vector3[][] panels, Vector2[][] inwards, Func<int, float, List<Segment>> slice)
		{
			Fade fade = new Fade { firsts = new int[panels.Length], lasts = new int[panels.Length] };
			float longest = 0, around = 0;
			foreach (Vector3[] p in panels)
			{
				longest = Math.Max(longest, Math.Max((p[2] - p[0]).magnitude, (p[3] - p[1]).magnitude));
				around += Wide(p);
			}
			int steps = Math.Max(2, (int)Math.Ceiling(longest / Step) + 1);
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
					for (int side = 0; side < 2; ++side) if (!Follow(column, side, inwards[i][side], slices[side])) return null;
					fade.columns.Add(column);
				}
				for (int j = 0; j < Edge; ++j) fade.columns[first + j] = fade.columns[first + Edge];
			}
			fade.Even(pixel);
			fade.SmoothRibs(panels.Length);
			foreach (Column column in fade.columns) for (int side = 0; side < 2; ++side) for (int k = 0; k <= column.Reach[side]; ++k) fade.Looks[side].Add(column.Spots[side][k].Look);
			return fade;
		}

		static float Wide(Vector3[] p) { return Math.Max((p[1] - p[0]).magnitude, (p[3] - p[2]).magnitude); }

		// Goes along the cabin's own surface, away from the joint
		static bool Follow(Column column, int side, Vector2 inwards, List<Segment>[] slices)
		{
			Spot[] spots = column.Spots[side] = new Spot[slices.Length];
			Vector2 at = column.At[side];
			for (int k = 0; k < slices.Length; ++k)
			{
				Segment line = Nearest(slices[k], at, inwards, k == 0 ? 0.08f : 0.03f, 0.6f);
				if (line == null && k == 0) line = Nearest(slices[k], at, inwards, 0.5f, 0.2f) ?? Nearest(slices[k], at, inwards, 9, -2);
				if (line == null) break;
				float t = Along(line, at);
				Spot spot = new Spot { IsThere = true, Look = line.Look, UV = line.UV0 + (line.UV1 - line.UV0) * t, Inwards = line.UVInwards, Light = line.LightAt(t) };
				if (k == 0)
				{
					Vector3 normal = line.Normal0 + (line.Normal1 - line.Normal0) * t;
					column.Normal[side] = normal.sqrMagnitude < 1e-6f ? new Vector3(line.FaceX, line.FaceY, 0) : normal.normalized;
				}
				else
				{
					// a jump in the texture is where something else starts, a window for instance
					Vector2 off = spot.UV - (spots[k - 1].UV + spots[k - 1].Inwards * Step);
					if (spot.Look != spots[k - 1].Look || Math.Abs(off.x) + Math.Abs(off.y) > 0.012f) break;
					spots[k - 1].RunsOn = true;
					column.Reach[side] = k;
				}
				spots[k] = spot;
				at = new Vector2(line.X0 + (line.X1 - line.X0) * t, line.Y0 + (line.Y1 - line.Y0) * t);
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
				for (int side = 0; side < 2; ++side)
				{
					for (int y = 0; y < Rows; ++y)
					{
						float far = y / (Rows - 1f);
						Colour(column, side, (side == 0 ? far : 1 - far) * column.Length, sheets[side], out main[side][y], out glow[side][y]);
					}
				}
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
			Sheet sheet = sheets[spot.Look];
			main = Vector3.Scale(sheet.Main.Smooth(uv), sheet.Tint);
			glow = Vector3.zero;
			if (sheet.Light == null) return;
			glow = Vector3.Scale(main, sheet.Glow(light));
			if (sheet.Shade > 0) main = main * (float)Math.Pow(sheet.Light.SmoothAlpha(light), sheet.Shade);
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
				into[y * width + x] = new Color32(Byte(c.x), Byte(c.y), Byte(c.z), 0); // no alpha: that's shine for some shaders
			}
		}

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
			int first = firsts[panel], last = lasts[panel];
			float x = first + (last - first) * across;
			uv = new Vector2((x + 0.5f) / Width, (0.5f + far * (Rows - 1)) / Rows);
			float turn = Ease(far);
			normal = (NormalAt(panel, across, 0) * (1 - turn) + NormalAt(panel, across, 1) * turn).normalized;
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
