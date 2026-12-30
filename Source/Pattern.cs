// Makes the pattern on the walls carry on across a joint. Cabins are often painted darker near their ends, or their
// panels stop short, so copying the last few centimetres looks like a patch. This looks at the texture along the cabin,
// finds how far back the usual pattern starts, and continues from there instead.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA
{
	// A small copy of a texture
	class Picture
	{
		public int Width, Height;
		public Color32[] Pixels;

		public Vector3 At(Vector2 uv)
		{
			int x = (int)((uv.x - Math.Floor(uv.x)) * Width), y = (int)((uv.y - Math.Floor(uv.y)) * Height);
			Color32 c = Pixels[Math.Min(y, Height - 1) * Width + Math.Min(x, Width - 1)];
			return new Vector3(c.r / 255f, c.g / 255f, c.b / 255f);
		}

		// The same, in between the pixels
		public Vector3 Smooth(Vector2 uv)
		{
			float x = (uv.x - (float)Math.Floor(uv.x)) * Width - 0.5f, y = (uv.y - (float)Math.Floor(uv.y)) * Height - 0.5f;
			int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
			float fx = x - x0, fy = y - y0;
			return (Pixel(x0, y0) * (1 - fx) + Pixel(x0 + 1, y0) * fx) * (1 - fy) + (Pixel(x0, y0 + 1) * (1 - fx) + Pixel(x0 + 1, y0 + 1) * fx) * fy;
		}

		public float SmoothAlpha(Vector2 uv)
		{
			float x = (uv.x - (float)Math.Floor(uv.x)) * Width - 0.5f, y = (uv.y - (float)Math.Floor(uv.y)) * Height - 0.5f;
			int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
			float fx = x - x0, fy = y - y0;
			return ((Alpha(x0, y0) * (1 - fx) + Alpha(x0 + 1, y0) * fx) * (1 - fy) + (Alpha(x0, y0 + 1) * (1 - fx) + Alpha(x0 + 1, y0 + 1) * fx) * fy) / 255f;
		}

		int Alpha(int x, int y) { return Pixels[(y + Height) % Height * Width + (x + Width) % Width].a; }

		Vector3 Pixel(int x, int y)
		{
			Color32 c = Pixels[(y + Height) % Height * Width + (x + Width) % Width];
			return new Vector3(c.r / 255f, c.g / 255f, c.b / 255f);
		}
	}

	static class Pattern
	{
		const float Step = 0.025f;
		const int Steps = 52; // how far into the cabin to look, in steps
		const int FurthestBack = 20; // how far back the pattern may restart
		const int ShortestRun = 3; // don't repeat anything shorter than this
		const float PreferClose = 0.06f; // only go further back if it looks noticeably better
		const float PreferLong = 0.12f; // repeating a short bit over and over looks like ripples
		const int LongEnough = 9; // steps
		const float Worse = 0.012f, Worthwhile = 0.015f;
		const float Noticeable = 0.25f;

		public static Action<Segment, int, float, float, float> Chosen; // for the tests: what was picked for each group of lines

		public static Action<float, float> Tried; // and what each option scored

		class Track
		{
			public Segment Line;
			public float[] Along; // sample places across the line
			public Segment[,] Cover; // the same surface further into the cabin, by step and place
			public Vector2[,] UV;
			public Vector3[,] Colour;
			public Vector3[] Usual;
		}

		// slice gives the outline at any depth. Works out where each line should take its texture from.
		public static void Continue(List<Segment> outline, float sliceDepth, Func<float, List<Segment>> slice, Func<int, Picture> pictures)
		{
			List<Segment>[] deeper = new List<Segment>[Steps];
			for (int k = 0; k < Steps; ++k) deeper[k] = slice(sliceDepth - k * Step);

			List<Track> tracks = new List<Track>();
			foreach (Segment line in outline)
			{
				Picture picture = line.Look < 0 ? null : pictures(line.Look);
				if (picture != null) tracks.Add(Follow(line, deeper, picture));
			}
			foreach (List<Track> group in GroupByTexture(tracks)) Choose(group, -sliceDepth);
		}

		static Track Follow(Segment line, List<Segment>[] deeper, Picture picture)
		{
			float dx = line.X1 - line.X0, dy = line.Y1 - line.Y0, length = (float)Math.Sqrt(dx * dx + dy * dy);
			int places = Math.Max(1, Math.Min(8, (int)Math.Ceiling(length / 0.06f)));
			Track track = new Track { Line = line, Along = new float[places], Cover = new Segment[Steps, places], UV = new Vector2[Steps, places], Colour = new Vector3[Steps, places], Usual = new Vector3[places] };
			for (int j = 0; j < places; ++j)
			{
				track.Along[j] = (j + 0.5f) / places;
				float x = line.X0 + dx * track.Along[j], y = line.Y0 + dy * track.Along[j];
				List<float> r = new List<float>(), g = new List<float>(), b = new List<float>();
				for (int k = 0; k < Steps; ++k)
				{
					foreach (Segment s in deeper[k])
					{
						if (s.Look != line.Look || s.FaceX * line.FaceX + s.FaceY * line.FaceY < 0.99f || s.DistanceTo(x, y) > 0.004f) continue;
						track.Cover[k, j] = s;
						track.UV[k, j] = OnLine(s, x, y);
						Vector3 c = track.Colour[k, j] = picture.At(track.UV[k, j]);
						r.Add(c.x); g.Add(c.y); b.Add(c.z);
						break;
					}
				}
				track.Usual[j] = new Vector3(Middle(r), Middle(g), Middle(b));
			}
			return track;
		}

		static float Middle(List<float> values)
		{
			if (values.Count == 0) return 0;
			values.Sort();
			return values[values.Count / 2];
		}

		// Texture position on the line through a segment, even past its ends
		static Vector2 OnLine(Segment s, float x, float y)
		{
			float dx = s.X1 - s.X0, dy = s.Y1 - s.Y0;
			return s.UV0 + (s.UV1 - s.UV0) * (((x - s.X0) * dx + (y - s.Y0) * dy) / (dx * dx + dy * dy));
		}

		// Lines whose texture runs on from one to the next have to restart at the same place, and so do the flat
		// sections that make up a curve, or they'd show up as patches
		static List<List<Track>> GroupByTexture(List<Track> tracks)
		{
			int[] group = new int[tracks.Count];
			Dictionary<Vector2, List<int>> corners = new Dictionary<Vector2, List<int>>();
			for (int i = 0; i < group.Length; ++i)
			{
				group[i] = i;
				Segment s = tracks[i].Line;
				for (int end = 0; end < 2; ++end)
				{
					Vector2 corner = end == 0 ? new Vector2(s.X0, s.Y0) : new Vector2(s.X1, s.Y1), uv = end == 0 ? s.UV0 : s.UV1;
					List<int> others;
					if (!corners.TryGetValue(corner, out others)) corners.Add(corner, others = new List<int>());
					foreach (int other in others)
					{
						Segment o = tracks[other].Line;
						Vector2 theirs = o.X0 == corner.x && o.Y0 == corner.y ? o.UV0 : o.UV1;
						float apart = Math.Abs(theirs.x - uv.x) + Math.Abs(theirs.y - uv.y);
						bool runsOn = apart < 0.004f, curve = apart < 0.03f && o.FaceX * s.FaceX + o.FaceY * s.FaceY > 0.7f;
						if (o.Look == s.Look && (runsOn || curve)) group[Slicer.Root(group, i)] = Slicer.Root(group, other);
					}
					others.Add(i);
				}
			}
			Dictionary<int, List<Track>> groups = new Dictionary<int, List<Track>>();
			for (int i = 0; i < group.Length; ++i)
			{
				List<Track> members;
				if (!groups.TryGetValue(Slicer.Root(group, i), out members)) groups.Add(Slicer.Root(group, i), members = new List<Track>());
				members.Add(tracks[i]);
			}
			return new List<List<Track>>(groups.Values);
		}

		static void Choose(List<Track> group, float length)
		{
			int best = -1, nearest = -1;
			float bestCost = float.MaxValue, nearestCost = 0;
			for (int back = 0; back <= FurthestBack; ++back)
			{
				int run = RunOf(group, back);
				if (run < ShortestRun) continue;

				float cost = 0, weight = 0;
				foreach (Track track in group)
				{
					float size = Length(track.Line);
					cost += (Difference(track, back, run, back + (int)Math.Ceiling(length / Step)) + PreferLong * Math.Max(0, 1 - run / (float)LongEnough) * Contrast(track, back, run)) * size;
					weight += size;
				}
				cost = cost / weight + PreferClose * back * Step;
				if (Tried != null) Tried(back * Step, cost);
				if (nearest < 0) { nearest = back; nearestCost = cost; }
				if (cost > bestCost + Worse) break; // past the end of this stretch, so whatever comes next is something else
				if (cost < bestCost) { bestCost = cost; best = back; }
			}
			if (nearestCost - bestCost < Worthwhile) best = nearest;
			int reach = best < 0 ? 0 : RunOf(group, best) - 1;
			if (Chosen != null) Chosen(group[0].Line, group.Count, best * Step, reach * Step, bestCost);
			if (best < 0) return;
			if (reach + 1 < LongEnough)
			{
				float contrast = 0;
				foreach (Track track in group) contrast += Contrast(track, best, reach + 1) / group.Count;
				if (contrast > Noticeable) return; // too short to repeat without it showing, so it gets stretched instead
			}

			foreach (Track track in group)
			{
				Segment from = track.Cover[best, track.Along.Length / 2], line = track.Line;
				line.UV0 = OnLine(from, line.X0, line.Y0);
				line.UV1 = OnLine(from, line.X1, line.Y1);
				line.UVInwards = from.UVInwards;
				line.Reach = reach * Step;
				line.Back = best * Step;
				line.Repeats = true;
			}
		}

		static int RunOf(List<Track> group, int from)
		{
			int run = Steps;
			foreach (Track track in group) run = Math.Min(run, Run(track, from));
			return run;
		}

		static float Length(Segment s) { return Segment.Distance(s.X0, s.Y0, s.X1, s.Y1, s.X1, s.Y1); }

		// For how many steps the texture carries on in a straight line from here
		static int Run(Track track, int from)
		{
			for (int k = from; k < Steps; ++k)
			{
				for (int j = 0; j < track.Along.Length; ++j)
				{
					if (track.Cover[k, j] == null) return k - from;
					if (k == from) continue;
					Vector2 off = track.UV[k, j] - (track.UV[from, j] + track.Cover[from, j].UVInwards * ((k - from) * Step));
					if (Math.Abs(off.x) + Math.Abs(off.y) > 0.004f) return k - from;
				}
			}
			return Steps - from;
		}

		// How far the result would be from the way this cabin usually looks
		static float Difference(Track track, int back, int run, int count)
		{
			float total = 0;
			for (int t = 0; t <= count; ++t)
			{
				int k = back + Bounce(t, run - 1);
				for (int j = 0; j < track.Along.Length; ++j)
				{
					Vector3 off = track.Colour[k, j] - track.Usual[j];
					total += Math.Abs(off.x) + Math.Abs(off.y) + Math.Abs(off.z);
				}
			}
			return total / (3 * (count + 1) * track.Along.Length);
		}

		// Whether this stretch has a pattern you'd notice repeating: 0 for plain, up to 1
		static float Contrast(Track track, int back, int run)
		{
			float total = 0;
			for (int j = 0; j < track.Along.Length; ++j)
			{
				Vector3 mean = Vector3.zero;
				for (int k = back; k < back + run; ++k) mean += track.Colour[k, j] * (1f / run);
				for (int k = back; k < back + run; ++k)
				{
					Vector3 off = track.Colour[k, j] - mean;
					total += Math.Abs(off.x) + Math.Abs(off.y) + Math.Abs(off.z);
				}
			}
			return Math.Min(1, 20 * total / (3 * run * track.Along.Length));
		}

		static int Bounce(int t, int reach)
		{
			t %= 2 * reach;
			return t <= reach ? t : 2 * reach - t;
		}
	}
}
