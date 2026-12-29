// Two things for cabins that weren't made to be one room, after the wall between them is gone.
//
// Many have a floor that lies in there as a separate deck, which stops a bit before the wall. The walls get joined below it, so
// there'd be a dip to step over. That gets a piece of deck, in the colours of both of them.
//
// And where a square doorway meets a round room, the shape they share has the corners of every beam in it. That becomes a
// doorway: the biggest plain rectangle in there, with a frame around it.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA
{
	partial class WallRemover
	{
		// ---- the deck ----

		struct Spot { public int Piece, Part, Corner; public float Height; public bool IsThere; }

		class Deck
		{
			public const float Wide = 1.1f, Step = 0.025f, Bin = 0.02f;
			public const int Columns = 88, Bins = 60;
			const float Lowest = -1.3f, Highest = -0.2f;

			public float Height;
			readonly Spot[] spots = new Spot[Columns * Bins];
			readonly List<Piece> pieces;
			readonly Vector2 up, right;
			readonly float outward;
			public readonly float[] Edge = new float[Columns]; // how far from the join it starts, or not a number
			readonly Spot[] edges = new Spot[Columns];

			public static float At(int column) { return -Wide + column * Step; }

			public Deck(List<Piece> pieces, EndView view, Vector2 up)
			{
				this.pieces = pieces;
				this.up = up;
				right = new Vector2(up.y, -up.x);
				outward = view.Outward;
			}

			// How far across, how far into the cabin, and how high
			Vector3 Turned(Vector3 p) { return new Vector3(p.x * right.x + p.y * right.y, -p.z * outward, p.x * up.x + p.y * up.y); }

			public bool Find(float start)
			{
				for (int i = 0; i < pieces.Count; ++i)
				{
					Piece piece = pieces[i];
					if (piece.Filter == null || !piece.IsVisible || piece.Prop != null || piece.CanCopyLook == null || piece.UV == null || piece.UV.Length != piece.Points.Length) continue;
					for (int part = 0; part < piece.Triangles.Length; ++part)
					{
						if (part >= piece.CanCopyLook.Length || !piece.CanCopyLook[part]) continue;
						int[] triangles = piece.Triangles[part];
						for (int t = 0; t + 2 < triangles.Length; t += 3) Draw(i, part, t, triangles, start);
					}
				}

				// the height that most of it has
				int[] count = new int[130];
				for (int c = 0; c < Columns; ++c) if (Math.Abs(At(c)) < 0.5f) for (int b = 0; b < 45; ++b) if (spots[c * Bins + b].IsThere) ++count[Math.Max(0, Math.Min(129, (int)((spots[c * Bins + b].Height - Lowest) * 100)))];
				int best = 0, most = 0;
				for (int i = 1; i < 129; ++i) { int sum = count[i - 1] + count[i] + count[i + 1]; if (sum > most) { most = sum; best = i; } }
				if (most < 120) return false;
				Height = Lowest + (best + 0.5f) / 100;

				int found = 0;
				for (int c = 0; c < Columns; ++c)
				{
					Edge[c] = float.NaN;
					for (int b = 0; b + 1 < Bins && b * Bin < start + 0.55f; ++b)
					{
						if (!IsDeck(c, b) || !IsDeck(c, b + 1)) continue;
						Edge[c] = b * Bin;
						edges[c] = spots[c * Bins + b];
						++found;
						break;
					}
				}
				return found > 4;
			}

			bool IsDeck(int column, int bin) { Spot spot = spots[column * Bins + bin]; return spot.IsThere && Math.Abs(spot.Height - Height) < 0.03f; }

			void Draw(int index, int part, int t, int[] triangles, float start)
			{
				Piece piece = pieces[index];
				Vector3 a = Turned(piece.Points[triangles[t]]), b = Turned(piece.Points[triangles[t + 1]]), c = Turned(piece.Points[triangles[t + 2]]);
				if (Math.Min(a.y, Math.Min(b.y, c.y)) > Bins * Bin || Math.Max(a.y, Math.Max(b.y, c.y)) < start || Math.Min(a.z, Math.Min(b.z, c.z)) > Highest) return;
				Vector3 normal = Vector3.Cross(b - a, c - a);
				if (Math.Abs(normal.z) < normal.magnitude * 0.9f) return; // not level
				float det = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
				if (Math.Abs(det) < 1e-9f) return;
				int c0 = Math.Max(0, (int)((Math.Min(a.x, Math.Min(b.x, c.x)) + Wide) / Step) - 1), c1 = Math.Min(Columns - 1, (int)((Math.Max(a.x, Math.Max(b.x, c.x)) + Wide) / Step) + 1);
				int b0 = Math.Max(0, (int)(Math.Max(start, Math.Min(a.y, Math.Min(b.y, c.y))) / Bin)), b1 = Math.Min(Bins - 1, (int)(Math.Max(a.y, Math.Max(b.y, c.y)) / Bin) + 1);
				for (int column = c0; column <= c1; ++column)
				{
					for (int bin = b0; bin <= b1; ++bin)
					{
						float x = At(column) + Step / 2 - a.x, y = (bin + 0.5f) * Bin - a.y;
						if (y + a.y < start) continue;
						float v = (x * (c.y - a.y) - y * (c.x - a.x)) / det, w = ((b.x - a.x) * y - (b.y - a.y) * x) / det;
						if (v < -1e-4f || w < -1e-4f || v + w > 1.0001f) continue;
						float height = a.z + (b.z - a.z) * v + (c.z - a.z) * w;
						int i = column * Bins + bin;
						if (height > Highest || height < Lowest || (spots[i].IsThere && spots[i].Height >= height)) continue;
						spots[i] = new Spot { Piece = index, Part = part, Corner = t, Height = height, IsThere = true };
					}
				}
			}

			// Grates and bolts leave a column without any here and there
			public void FillCracks()
			{
				for (int c = 1; c + 1 < Columns; ++c)
				{
					if (!float.IsNaN(Edge[c]) || float.IsNaN(Edge[c - 1])) continue;
					int next = c;
					while (next < Columns && next < c + 3 && float.IsNaN(Edge[next])) ++next;
					if (next >= Columns || float.IsNaN(Edge[next])) continue;
					Edge[c] = Edge[c - 1];
					edges[c] = edges[c - 1];
				}
			}

			public int LookOf(int column) { return edges[column].Piece * 64 + edges[column].Part; }

			// The texture of the deck right at its edge
			public void Texture(int column, float x, out Vector2 uv, out Vector2 light)
			{
				Spot spot = edges[column];
				Piece piece = pieces[spot.Piece];
				int[] triangles = piece.Triangles[spot.Part];
				int i = triangles[spot.Corner], j = triangles[spot.Corner + 1], k = triangles[spot.Corner + 2];
				Vector3 a = Turned(piece.Points[i]), b = Turned(piece.Points[j]), c = Turned(piece.Points[k]);
				float px = x - a.x, py = Edge[column] + Bin / 2 - a.y, det = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
				float v = (px * (c.y - a.y) - py * (c.x - a.x)) / det, w = ((b.x - a.x) * py - (b.y - a.y) * px) / det;
				uv = piece.UV[i] + (piece.UV[j] - piece.UV[i]) * v + (piece.UV[k] - piece.UV[i]) * w;
				light = piece.UV2 == null || piece.UV2.Length != piece.Points.Length ? Vector2.zero : piece.UV2[i] + (piece.UV2[j] - piece.UV2[i]) * v + (piece.UV2[k] - piece.UV2[i]) * w;
			}
		}

		// Returns how much of it was made, in metres across and along
		static string Bridge(Lining[] linings, List<Piece> piecesA, List<Piece> piecesB, EndView viewA, EndView viewB, Opening opening, Vector2 up)
		{
			const float Smallest = 0.04f, Longest = 1.1f, Overlap = 0.012f, Thick = 0.05f;
			if (up.sqrMagnitude < 0.5f) return "";
			Deck[] decks = { new Deck(piecesA, viewA, up), new Deck(piecesB, viewB, up) };
			if (!decks[0].Find(-viewA.SliceDepth) || !decks[1].Find(-viewB.SliceDepth)) return "";
			if (Math.Abs(decks[0].Height - decks[1].Height) > 0.15f) return ", the floors aren't level";
			foreach (Deck deck in decks) deck.FillCracks();

			float height = (decks[0].Height + decks[1].Height) / 2, longest = 0;
			Vector2 right = new Vector2(up.y, -up.x);
			Vector3 up3 = up, right3 = right;
			bool[] isNeeded = new bool[Deck.Columns];
			int count = 0;
			for (int c = 0; c < Deck.Columns; ++c)
			{
				float gap = decks[0].Edge[c] + decks[1].Edge[c], x = Deck.At(c) + Deck.Step / 2;
				if (float.IsNaN(gap) || gap < Smallest || gap > Longest) continue;
				Vector2 above = right * x + up * (height + 0.03f), below = right * x + up * (height - 0.035f);
				if (opening.DistanceAt(above.x, above.y) > -0.003f || opening.DistanceAt(below.x, below.y) > 0) continue; // outside, or the join has a floor there already
				isNeeded[c] = true;
				longest = Math.Max(longest, gap);
				++count;
			}
			if (count < 6) return "";
			for (int c = 0; c < Deck.Columns; ++c)
			{
				if (!isNeeded[c]) continue;
				float x0 = Deck.At(c), x1 = x0 + Deck.Step, z0 = -decks[0].Edge[c], z1 = decks[1].Edge[c], middle = (z0 + z1) / 2;
				for (int side = 0; side < 2; ++side)
				{
					Lining lining = linings[side];
					Vector2 uv0, uv1, light0, light1;
					decks[side].Texture(c, x0, out uv0, out light0);
					decks[side].Texture(c, x1, out uv1, out light1);
					float from = side == 0 ? z0 - Overlap : z1 + Overlap, own = decks[side].Height + 0.001f;
					Vector3 low = up3 * own, half = up3 * (height + 0.001f), along = Vector3.forward;
					List<int> triangles = lining.TrianglesFor(decks[side].LookOf(c));
					Plate(lining, triangles, up3, right3 * x0 + low + along * from, right3 * x1 + low + along * from, right3 * x0 + half + along * middle, right3 * x1 + half + along * middle, uv0, uv1, light0, light1);
					int first = lining.SolidPoints.Count;
					float under = from + (side == 0 ? -0.1f : 0.1f); // what kerbals walk on starts a bit further in, there may not be a slot between the two
					lining.SolidPoints.AddRange(new[] { right3 * x0 + low + along * under, right3 * x1 + low + along * under, right3 * x0 + half + along * middle, right3 * x1 + half + along * middle });
					Lining.Quad(lining.SolidPoints, lining.SolidTriangles, first, up3);
					// its sides, where it ends
					for (int end = 0; end < 2; ++end)
					{
						int next = end == 0 ? c - 1 : c + 1;
						if (next >= 0 && next < Deck.Columns && isNeeded[next]) continue;
						float x = end == 0 ? x0 : x1;
						Vector2 uv = end == 0 ? uv0 : uv1, light = end == 0 ? light0 : light1;
						Plate(lining, triangles, end == 0 ? -right3 : right3, right3 * x + low + along * from, right3 * x + half + along * middle, right3 * x + low - up3 * Thick + along * from, right3 * x + half - up3 * Thick + along * middle, uv, uv, light, light);
					}
				}
			}
			return ", deck " + (count * Deck.Step).ToString("0.00") + " x " + longest.ToString("0.00") + " at " + height.ToString("0.00");
		}

		static void Plate(Lining lining, List<int> triangles, Vector3 facing, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uv0, Vector2 uv1, Vector2 light0, Vector2 light1)
		{
			int first = lining.Points.Count;
			lining.Points.AddRange(new[] { a, b, c, d });
			for (int i = 0; i < 4; ++i) lining.Normals.Add(facing);
			lining.UV.AddRange(new[] { uv0, uv1, uv0, uv1 });
			lining.Light.AddRange(new[] { light0, light1, light0, light1 });
			Lining.Quad(lining.Points, triangles, first, facing);
		}

		// ---- the doorway ----

		// Hands back the outline of the smaller cabin as a plain doorway, or null if the shape is fine as it is
		static List<Segment> PlainDoorway(Opening found, List<Segment> outlineA, List<Segment> outlineB, List<Piece> piecesA, List<Piece> piecesB, Vector2 up, out int side, out string seen, out Vector2 sill)
		{
			sill = Vector2.zero;
			const float Plain = 0.95f, Clear = 0.045f, Step = 0.02f, Corner = 0.09f;
			const int Half = 70;
			side = found.AreaA < found.AreaB ? 0 : 1;
			seen = " (up " + up.ToString("0.0") + ")";
			if (up.sqrMagnitude < 0.5f || found.IsCompartment || found.Area > Math.Max(found.AreaA, found.AreaB) * 0.7f) return null;
			// is the bigger one in the way in the upper half? The floor doesn't count, that's where they're meant to meet
			float around = 0, inTheWay = 0;
			foreach (Opening.Edge edge in found.Edges)
			{
				float length = (float)Math.Sqrt((edge.X1 - edge.X0) * (edge.X1 - edge.X0) + (edge.Y1 - edge.Y0) * (edge.Y1 - edge.Y0));
				around += length;
				if ((side == 0 ? edge.SolidB : edge.SolidA) && (edge.X0 + edge.X1) * up.x + (edge.Y0 + edge.Y1) * up.y > 0.2f) inTheWay += length;
			}
			seen = " (" + (inTheWay * 100 / Math.Max(0.01f, around)).ToString("0") + "% in the way)";
			if (inTheWay < around * 0.06f && found.Plainness > Plain) return null;

			// how far it goes to both sides at every height
			Vector2 right = new Vector2(up.y, -up.x);
			float[] wide = new float[2 * Half + 1];
			for (int row = -Half; row <= Half; ++row)
			{
				float most = 0;
				for (int i = 0; i <= Half; ++i)
				{
					// away from the walls and the ceiling, but right down to the floor
					bool isFree = true;
					foreach (int way in new[] { -1, 1 })
					{
						Vector2 spot = right * (way * i * Step) + up * (row * Step), aside = spot + right * (way * Clear), above = spot + up * Clear;
						isFree &= found.DistanceAt(spot.x, spot.y) < -0.004f && found.DistanceAt(aside.x, aside.y) < 0 && found.DistanceAt(above.x, above.y) < 0;
					}
					if (!isFree) break;
					most = i * Step;
				}
				wide[row + Half] = most;
			}
			float best = 0, x = 0, low = 0, high = 0;
			for (int from = 0; from >= -Half && wide[from + Half] > 0; --from)
			{
				float narrow = float.MaxValue;
				for (int row = from; row <= 0; ++row) narrow = Math.Min(narrow, wide[row + Half]);
				for (int to = 0; to <= Half; ++to)
				{
					narrow = Math.Min(narrow, wide[to + Half]);
					if (narrow <= 0) break;
					float area = 2 * narrow * (to - from) * Step;
					if (area <= best) continue;
					best = area;
					x = narrow;
					low = from * Step;
					high = to * Step;
				}
			}
			seen += ", box " + (2 * x).ToString("0.00") + " x " + (high - low).ToString("0.00");
			if (best < SmallestOpening || best < found.Area * 0.5f || x < 0.28f || high - low < 0.7f) return null;

			sill = new Vector2(x, low);

			// one ordinary colour all around, not the black one from deep down in a groove
			List<Segment> outline = side == 0 ? outlineA : outlineB;
			List<Piece> pieces = side == 0 ? piecesA : piecesB;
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
			Segment look = tones.Count == 0 ? null : tones[tones.Count / 2].Value;

			List<Vector2> loop = new List<Vector2>();
			float round = Math.Min(Corner, x * 0.5f);
			for (int quarter = 0; quarter < 4; ++quarter)
			{
				Vector2 middle = new Vector2((quarter == 0 || quarter == 3 ? 1 : -1) * (x - round), quarter < 2 ? high - round : low + round);
				for (int i = 0; i <= 5; ++i)
				{
					float angle = (quarter + i / 5f) * Mathf.PI / 2;
					Vector2 p = middle + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * round;
					loop.Add(right * p.x + up * p.y);
				}
			}
			List<Segment> plain = new List<Segment>();
			Vector2 center = up * ((low + high) / 2);
			for (int i = 0; i < loop.Count; ++i)
			{
				Vector2 a = loop[i], b = loop[(i + 1) % loop.Count];
				if ((b - a).sqrMagnitude < 1e-8f) continue;
				Vector2 along = (b - a).normalized, face = new Vector2(-along.y, along.x);
				if (Vector2.Dot(face, center - (a + b) * 0.5f) < 0) face = -face;
				Segment s = new Segment { Side = side, X0 = a.x, Y0 = a.y, X1 = b.x, Y1 = b.y, FaceX = face.x, FaceY = face.y };
				s.Normal0 = s.Normal1 = new Vector3(face.x, face.y, 0);
				if (look != null)
				{
					s.Look = look.Look;
					s.UV0 = s.UV1 = (look.UV0 + look.UV1) * 0.5f;
					s.Light0 = s.Light1 = (look.Light0 + look.Light1) * 0.5f;
					s.HasLight = look.HasLight;
				}
				plain.Add(s);
			}
			return plain;
		}

		// Something to walk on, right through the doorway and up to the floors of both cabins. "sill" is how far it goes to both sides, and how high it is.
		static void AddSill(Lining lining, EndView viewA, EndView viewB, Vector2 up, Vector2 sill)
		{
			Vector3 right3 = new Vector2(up.y, -up.x), low = (Vector3)(up * sill.y), along = Vector3.forward;
			float from = viewA.SliceDepth - 0.12f, to = -viewB.SliceDepth + 0.12f;
			int first = lining.SolidPoints.Count;
			lining.SolidPoints.AddRange(new[] { -right3 * sill.x + low + along * from, right3 * sill.x + low + along * from, -right3 * sill.x + low + along * to, right3 * sill.x + low + along * to });
			Lining.Quad(lining.SolidPoints, lining.SolidTriangles, first, up);
		}

		// Which way is up in there, seen from the join. Nothing if nobody can tell, or if that's along the join.
		static Vector2 UpAt(Side side, Matrix4x4 worldToJoint)
		{
			InternalModel model = side.Hatch.internalModel;
			Builder.Room room = Builder.Room.Of(model);
			Vector3 up = Vector3.zero;
			if (room != null) up = room.Root.TransformDirection(room.Up);
			else foreach (InternalSeat seat in model.seats)
			{
				Transform point = seat == null ? null : Builder.Room.PointOf(seat, model.transform);
				if (point != null) up += point.up;
			}
			up = worldToJoint.MultiplyVector(up).normalized;
			Vector2 flat = up;
			return flat.magnitude < 0.9f ? Vector2.zero : flat.normalized;
		}
	}
}
