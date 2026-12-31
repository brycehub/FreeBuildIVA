// Two cabins that are about the same size but not the same shape. Straight surfaces would leave bits of both end walls standing:
// a step in the floor, a strip above the ceiling. Instead everything runs at a slant from one shape to the other, all the way
// around, in plain panels that go from corner to corner.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA
{
	class Taper
	{
		const float AlikeEnough = 0.68f; // how much of the bigger one they have to share
		const float Same = 0.02f; // closer than this all around, straight surfaces are fine
		const float Furthest = 0.6f;

		// From a corner of one shape to a corner of the other, or to wherever its edge is in that direction
		public struct Rib { public Vector2 A, B; }

		class Corner { public float Angle; public Vector2 At; public Corner Partner; }

		public readonly Opening[] Shapes = new Opening[2]; // each cabin's own outline
		public readonly List<Rib> Ribs = new List<Rib>(); // anticlockwise
		public Vector2 Middle { get; private set; }

		public static Taper Find(Opening shared, List<Segment> outlineA, List<Segment> outlineB)
		{
			if (shared.IsCompartment || shared.Area < Math.Max(shared.AreaA, shared.AreaB) * AlikeEnough) return null;
			Opening a = Opening.FindAlone(outlineA, 0, true), b = Opening.FindAlone(outlineB, 1, true);
			if (a == null || b == null) return null;

			Vector2 sum = Vector2.zero;
			float length = 0;
			foreach (Opening.Edge edge in shared.Edges)
			{
				float size = Opening.Size(edge);
				sum += new Vector2(edge.X0 + edge.X1, edge.Y0 + edge.Y1) * (0.5f * size);
				length += size;
			}
			foreach (Vector2 middle in new[] { sum * (1 / Math.Max(length, 1e-6f)), Vector2.zero })
			{
				Taper taper = new Taper { Middle = middle };
				taper.Shapes[0] = a;
				taper.Shapes[1] = b;
				if (taper.Trace(false) && (taper.Trace(true) || taper.Trace(false))) return taper;
			}
			return null;
		}

		// Only works if you can see all of both shapes from the middle
		bool Trace(bool byBends)
		{
			Ribs.Clear();
			List<Corner>[] corners = new List<Corner>[2];
			for (int side = 0; side < 2; ++side) if ((corners[side] = CornersOf(Shapes[side])) == null) return false;

			if (byBends) PairBends(corners[0], corners[1]);

			// corners that belong together: each is the other's nearest
			const float Near = 0.2f;
			foreach (Corner one in corners[0])
			{
				if (one.Partner != null) continue;
				Corner two = Nearest(corners[1], one, byBends);
				if (two != null && two.Partner == null && Between(one, two) < Near && Nearest(corners[0], two, byBends) == one && FitsIn(corners[0], one, two)) { one.Partner = two; two.Partner = one; }
			}
			List<KeyValuePair<float, Rib>> ribs = new List<KeyValuePair<float, Rib>>();
			foreach (Corner one in corners[0])
			{
				float other = one.Partner != null ? one.Partner.Angle : byBends ? Across(corners[0], one.Angle) : one.Angle;
				ribs.Add(new KeyValuePair<float, Rib>(Turn(0, one.Angle + Turn(one.Angle, other) / 2), new Rib { A = one.At, B = one.Partner != null ? one.Partner.At : EdgeAt(corners[1], other) }));
			}
			foreach (Corner two in corners[1])
			{
				if (two.Partner != null) continue;
				float other = byBends ? Across(corners[1], two.Angle) : two.Angle;
				ribs.Add(new KeyValuePair<float, Rib>(Turn(0, two.Angle + Turn(two.Angle, other) / 2), new Rib { A = EdgeAt(corners[0], other), B = two.At }));
			}
			ribs.Sort((p, q) => p.Key.CompareTo(q.Key));

			float most = 0;
			for (int i = 0; i < ribs.Count; ++i)
			{
				// they may not cross
				Rib rib = ribs[i].Value, next = ribs[(i + 1) % ribs.Count].Value;
				if (Turn(AngleOf(rib.A), AngleOf(next.A)) < -0.002f || Turn(AngleOf(rib.B), AngleOf(next.B)) < -0.002f) return false;
				most = Math.Max(most, (rib.A - rib.B).magnitude);
				Ribs.Add(rib);
			}
			return Ribs.Count >= 3 && most > Same && most < Furthest;
		}

		// Corners where the wall bends the same way on both sides, like the top and the bottom of the padding. Those belong together
		// even if another one is a little nearer.
		static void PairBends(List<Corner> ones, List<Corner> twos)
		{
			const float Near = 0.3f, Alike = 0.5f, Weight = 0.3f, Bend = 0.25f;
			List<KeyValuePair<float, Corner[]>> pairs = new List<KeyValuePair<float, Corner[]>>();
			for (int i = 0; i < ones.Count; ++i)
			{
				float before = WayFrom(ones, i, -1), after = WayFrom(ones, i, 1);
				if (Math.Abs(Turn(before + (float)Math.PI, after)) < Bend) continue; // hardly a corner
				for (int j = 0; j < twos.Count; ++j)
				{
					float apart = Between(ones[i], twos[j]);
					if (apart > Near) continue;
					float different = Math.Abs(Turn(before, WayFrom(twos, j, -1))) + Math.Abs(Turn(after, WayFrom(twos, j, 1)));
					if (different < Alike) pairs.Add(new KeyValuePair<float, Corner[]>(apart + different * Weight, new[] { ones[i], twos[j] }));
				}
			}
			pairs.Sort((p, q) => p.Key.CompareTo(q.Key));
			foreach (KeyValuePair<float, Corner[]> pair in pairs)
			{
				Corner one = pair.Value[0], two = pair.Value[1];
				if (one.Partner != null || two.Partner != null || !FitsIn(ones, one, two)) continue;
				one.Partner = two;
				two.Partner = one;
			}
		}

		// The direction the wall goes from a corner, looked at over a few centimetres
		static float WayFrom(List<Corner> corners, int i, int step)
		{
			float left = 0.06f;
			Vector2 from = corners[i].At, at = from;
			for (int k = 1; k < corners.Count; ++k)
			{
				Vector2 next = corners[((i + step * k) % corners.Count + corners.Count) % corners.Count].At;
				float length = (next - at).magnitude;
				if (length >= left) { at += (next - at) * (left / length); break; }
				left -= length;
				at = next;
			}
			return (float)Math.Atan2(at.y - from.y, at.x - from.x);
		}

		// Whether two corners can be connected without crossing the pairs there are
		static bool FitsIn(List<Corner> ones, Corner one, Corner two)
		{
			foreach (Corner other in ones)
			{
				if (other.Partner == null || other == one) continue;
				float here = Turn(other.Angle, one.Angle), there = Turn(other.Partner.Angle, two.Angle);
				if (Math.Abs(here) < 1.5f && here * there <= 0) return false;
			}
			return true;
		}

		// Which direction on the other shape goes with a direction on this one: the pairs on either side of it say how far it's moved
		static float Across(List<Corner> corners, float angle)
		{
			Corner before = null, after = null;
			float back = float.MaxValue, on = float.MaxValue;
			foreach (Corner corner in corners)
			{
				if (corner.Partner == null) continue;
				float turn = Turn(angle, corner.Angle), full = (float)(2 * Math.PI);
				float ahead = turn < 0 ? turn + full : turn, behind = ahead == 0 ? 0 : full - ahead;
				if (ahead < on) { on = ahead; after = corner; }
				if (behind < back) { back = behind; before = corner; }
			}
			if (before == null || back + on < 1e-6f) return angle;
			float moved = Turn(before.Angle, before.Partner.Angle), then = Turn(after.Angle, after.Partner.Angle);
			return angle + moved + (then - moved) * back / (back + on);
		}

		float AngleOf(Vector2 p) { return (float)Math.Atan2(p.y - Middle.y, p.x - Middle.x); }

		// The shortest way around from one angle to another
		static float Turn(float from, float to)
		{
			float turn = (to - from) % (float)(2 * Math.PI);
			return turn > Math.PI ? turn - (float)(2 * Math.PI) : turn < -Math.PI ? turn + (float)(2 * Math.PI) : turn;
		}

		static float Between(Corner a, Corner b) { return Math.Abs(Turn(a.Angle, b.Angle)); }

		static Corner Nearest(List<Corner> corners, Corner to, bool onlyFree)
		{
			Corner best = null;
			foreach (Corner corner in corners) if (!(onlyFree && corner.Partner != null) && (best == null || Between(corner, to) < Between(best, to))) best = corner;
			return best;
		}

		// Where the line between two corners is, in some direction
		Vector2 EdgeAt(List<Corner> corners, float angle)
		{
			Vector2 way = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));
			for (int i = 0; i < corners.Count; ++i)
			{
				Vector2 a = corners[i].At - Middle, along = corners[(i + 1) % corners.Count].At - corners[i].At;
				float cross = way.x * along.y - way.y * along.x;
				if (Math.Abs(cross) < 1e-9f) continue;
				float distance = (a.x * along.y - a.y * along.x) / cross, on = (a.x * way.y - a.y * way.x) / cross;
				if (distance > 0 && on >= -1e-4f && on <= 1.0001f) return Middle + way * distance;
			}
			return corners[0].At;
		}

		// Goes around a shape and keeps what really is a corner
		List<Corner> CornersOf(Opening shape)
		{
			const float Straight = 0.0012f, Beside = 0.0008f;
			List<float> angles = new List<float>();
			foreach (Opening.Edge edge in shape.Edges)
			{
				foreach (Vector2 end in new[] { new Vector2(edge.X0, edge.Y0), new Vector2(edge.X1, edge.Y1) })
				{
					// both sides of it, so walls that run straight at the middle come out too
					angles.Add(AngleOf(end) - Beside);
					angles.Add(AngleOf(end) + Beside);
				}
			}
			angles.Sort();
			List<Vector2> loop = new List<Vector2>();
			int missing = 0;
			foreach (float angle in angles)
			{
				float reach;
				if (!Reach(shape, angle, out reach)) return null;
				if (reach == 0) { ++missing; continue; } // a crack
				loop.Add(Middle + new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle)) * reach);
			}
			if (loop.Count < 6 || missing > angles.Count / 10) return null;

			// start from the two points furthest apart, then add whatever sticks out most from the line between its neighbours
			int first = 0, second = 0;
			for (int i = 0; i < loop.Count; ++i) if ((loop[i] - Middle).sqrMagnitude > (loop[first] - Middle).sqrMagnitude) first = i;
			for (int i = 0; i < loop.Count; ++i) if ((loop[i] - loop[first]).sqrMagnitude > (loop[second] - loop[first]).sqrMagnitude) second = i;
			List<int> kept = new List<int> { Math.Min(first, second), Math.Max(first, second) };
			for (bool any = true; any && kept.Count < 60;)
			{
				any = false;
				for (int k = 0; k < kept.Count; ++k)
				{
					int from = kept[k], to = k + 1 < kept.Count ? kept[k + 1] : kept[0] + loop.Count, worst = -1;
					float most = Straight;
					for (int i = from + 1; i < to; ++i)
					{
						Vector2 p = loop[i % loop.Count], a = loop[from], b = loop[to % loop.Count];
						float off = Segment.Distance(p.x, p.y, a.x, a.y, b.x, b.y);
						if (off > most) { most = off; worst = i; }
					}
					if (worst < 0) continue;
					kept.Add(worst % loop.Count);
					kept.Sort();
					any = true;
					break;
				}
			}
			List<Corner> corners = new List<Corner>();
			foreach (int i in kept) corners.Add(new Corner { At = loop[i], Angle = AngleOf(loop[i]) });
			return corners;
		}

		// How far it is to the edge. False if there's more than one in that direction, 0 if there's none.
		bool Reach(Opening shape, float angle, out float reach)
		{
			const float Together = 0.04f, Crack = 0.003f; // a small step where the floor meets the wall is fine
			float wx = (float)Math.Cos(angle), wy = (float)Math.Sin(angle), nearest = float.MaxValue, furthest = 0;
			foreach (Opening.Edge edge in shape.Edges)
			{
				float ax = edge.X0 - Middle.x, ay = edge.Y0 - Middle.y, dx = edge.X1 - edge.X0, dy = edge.Y1 - edge.Y0, cross = wx * dy - wy * dx;
				if (Math.Abs(cross) < 1e-9f) continue;
				float distance = (ax * dy - ay * dx) / cross, on = (ax * wy - ay * wx) / cross;
				float loose = Crack / Math.Max(Crack, (float)Math.Sqrt(dx * dx + dy * dy));
				if (distance <= 0 || on < -loose || on > 1 + loose) continue;
				nearest = Math.Min(nearest, distance);
				furthest = Math.Max(furthest, distance);
			}
			reach = furthest;
			return furthest == 0 || (furthest > 0.1f && furthest - nearest < Together);
		}
	}
}
