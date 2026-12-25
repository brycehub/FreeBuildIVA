using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Floors, walls, ladders and flags: made here instead of taken from another mod, so they come in any size.
	// A saved layout calls them "build:kind|look|width|length", for instance "build:floor|carpet|1.2|2".
	public class Structure
	{
		public const string Prefix = "build:";
		public const string Floor = "floor", Deck = "deck", Wall = "wall", Door = "door", Half = "half", Ladder = "ladder", Flag = "flag";
		public const string LadderName = "InteriorBuilder ladder";
		const int Kerbals = 16, Interior = 20;
		const float FloorThick = 0.03f, WallThick = 0.04f, LadderWide = 0.4f, Rung = 0.25f, Gap = 0.64f; // a kerbal is 40 cm across

		public string Kind, Look;
		public float Wide, Long; // Long is the height of whatever stands up

		public static bool Is(string source) { return source != null && source.StartsWith(Prefix, StringComparison.Ordinal); }
		public bool IsFlat { get { return Kind == Floor || Kind == Deck; } }
		public bool IsWall { get { return Kind == Wall || Kind == Door || Kind == Half; } }
		public bool IsLadder { get { return Kind == Ladder; } }
		public bool IsFlag { get { return Kind == Flag; } }

		public static Structure Read(string source)
		{
			if (!Is(source)) return null;
			string[] parts = source.Substring(Prefix.Length).Split('|');
			Structure shape = new Structure { Kind = parts[0], Look = parts.Length > 1 ? parts[1] : "" };
			float wide = 1, high = 1;
			if (parts.Length > 3)
			{
				float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out wide);
				float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out high);
			}
			return shape.Sized(wide, high);
		}

		public string Source { get { return Prefix + Kind + "|" + Look + "|" + Wide.ToString("0.###", CultureInfo.InvariantCulture) + "|" + Long.ToString("0.###", CultureInfo.InvariantCulture); } }

		public Structure Sized(float wide, float high)
		{
			if (float.IsNaN(wide)) wide = 1;
			if (float.IsNaN(high)) high = 1;
			return new Structure
			{
				Kind = Kind, Look = Look,
				Wide = IsLadder ? LadderWide : Mathf.Round(Mathf.Clamp(wide, 0.1f, 12) * 100) / 100,
				Long = Mathf.Round(Mathf.Clamp(high, IsLadder ? 0.3f : 0.1f, 12) * 100) / 100
			};
		}

		public Structure InLook(string look) { return new Structure { Kind = Kind, Look = look, Wide = Wide, Long = Long }; }

		// ---- the parts list ----

		static readonly string[] kinds = { Floor, Deck, Wall, Door, Half, Ladder };

		static string NameOf(string kind)
		{
			switch (kind)
			{
				case Floor: return "Floor";
				case Deck: return "Ladder floor";
				case Wall: return "Wall";
				case Door: return "Doorway";
				case Half: return "Half wall";
				case Ladder: return "Ladder";
				default: return "Flag";
			}
		}

		public static string[] LooksOf(string kind)
		{
			switch (kind)
			{
				case Floor: case Deck: return new[] { "carpet", "grip", "steel", "white", "grey", "wood", "slate" };
				case Ladder: return new[] { "steel", "white", "yellow" };
				default: return new[] { "white", "grey", "padded", "cream", "wood", "steel", "smooth" };
			}
		}

		public string Next()
		{
			string[] looks = LooksOf(Kind);
			return looks[(Array.IndexOf(looks, Look) + 1) % looks.Length];
		}

		static Structure Usual(string kind, string look)
		{
			float wide = 1, high = 1;
			if (kind == Deck) wide = high = 1.2f;
			if (kind == Door) wide = 1.2f;
			if (kind == Half) high = 0.5f;
			return new Structure { Kind = kind, Look = look }.Sized(wide, high);
		}

		public static List<Entry> Entries()
		{
			List<Entry> all = new List<Entry>();
			foreach (string kind in kinds) foreach (string look in LooksOf(kind)) all.Add(EntryFor(Usual(kind, look).Source));
			foreach (string url in Flags()) all.Add(EntryFor(FlagShape(url).Source));
			return all;
		}

		public static Entry EntryFor(string source)
		{
			Structure shape = Read(source);
			if (shape == null) return null;
			Bounds bounds = new Bounds(new Vector3(0, shape.Long / 2, 0), new Vector3(shape.Wide, shape.Long, WallThick));
			if (shape.IsFlat) bounds = new Bounds(new Vector3(0, FloorThick / 2, 0), new Vector3(shape.Wide, FloorThick, shape.Long));
			if (shape.IsLadder) bounds = new Bounds(new Vector3(0, shape.Long / 2, 0.055f), new Vector3(shape.Wide + 0.03f, shape.Long, 0.11f));
			if (shape.IsFlag) bounds = new Bounds(new Vector3(0, FlagThick / 2, 0), new Vector3(shape.Wide, FlagThick, shape.Long));
			Entry entry = new Entry { Source = source, Mod = "Interior Builder", Category = shape.IsFlag ? Catalog.Flags : Catalog.Building, Bounds = bounds, IsFixed = true, Up = Vector3.up, Front = Vector3.forward };
			if (shape.IsFlag)
			{
				entry.Name = shape.Look == Ours ? "This ship's flag" : FlagName(shape.Look);
				entry.Mod = FlagMod(shape.Look);
				entry.Sticks = true;
			}
			else entry.Name = NameOf(shape.Kind) + ", " + (shape.Look == "cream" ? "cream pads" : shape.Look == "padded" ? "blue pads" : shape.Look);
			return entry;
		}

		// ---- flags ----

		public const string Ours = "*"; // whatever flag the ship flies
		const float FlagThick = 0.004f;

		// Every flag the game knows, from any mod
		static List<string> Flags()
		{
			List<string> urls = new List<string> { Ours };
			foreach (GameDatabase.TextureInfo info in GameDatabase.Instance.databaseTexture)
			{
				if (info == null || info.texture == null || info.name.IndexOf('|') >= 0) continue;
				string[] folders = info.name.Split('/');
				// the game's own rule: a picture right inside a folder called Flags
				if (folders.Length > 1 && string.Equals(folders[folders.Length - 2], "Flags", StringComparison.OrdinalIgnoreCase) && !urls.Contains(info.name)) urls.Add(info.name);
			}
			urls.Sort((a, b) =>
			{
				bool isOurs = a == Ours, isStock = a.StartsWith("Squad", StringComparison.Ordinal);
				if (isOurs != (b == Ours)) return isOurs ? -1 : 1;
				if (isStock != b.StartsWith("Squad", StringComparison.Ordinal)) return isStock ? -1 : 1;
				return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
			});
			return urls;
		}

		static string FlagName(string url)
		{
			string name = url.Substring(url.LastIndexOf('/') + 1).Replace('_', ' ').Trim();
			return name == "" ? "Flag" : char.ToUpperInvariant(name[0]) + name.Substring(1);
		}

		static Structure FlagShape(string url)
		{
			Texture picture = url == Ours ? null : GameDatabase.Instance.GetTexture(url, false);
			float shape = picture == null || picture.width < 2 || picture.height < 2 ? 1.6f : Mathf.Clamp(picture.width / (float)picture.height, 0.4f, 3);
			// the usual flag is 256 by 160 but often stored as a square
			if (Mathf.Abs(shape - 1) < 0.01f) shape = 1.6f;
			return new Structure { Kind = Flag, Look = url }.Sized(0.4f, 0.4f / shape);
		}

		static string FlagMod(string url)
		{
			int slash = url.IndexOf('/');
			return url == Ours || slash < 0 ? "Stock" : Catalog.ModName(url.Substring(0, slash));
		}

		static Texture FlagPicture(string url, Part part)
		{
			if (url == Ours)
			{
				url = part != null && !string.IsNullOrEmpty(part.flagURL) ? part.flagURL : HighLogic.LoadedSceneIsEditor && !string.IsNullOrEmpty(EditorLogic.FlagURL) ? EditorLogic.FlagURL : HighLogic.CurrentGame != null ? HighLogic.CurrentGame.flagURL : null;
			}
			Texture picture = string.IsNullOrEmpty(url) ? null : GameDatabase.Instance.GetTexture(url, false);
			return picture ?? GameDatabase.Instance.GetTexture("Squad/Flags/default", false);
		}

		// ---- making them ----

		// "part" is the one whose flag to show, if any
		public static GameObject Make(string source, Part part)
		{
			Structure shape = Read(source);
			if (shape == null) return null;
			GameObject made = new GameObject(shape.IsFlag ? "flag" : NameOf(shape.Kind)) { layer = Interior };
			Shape body = new Shape();
			float w = shape.Wide / 2, h = shape.Long;
			switch (shape.Kind)
			{
				case Floor:
					body.Slab(new Vector3(-w, 0, -h / 2), new Vector3(w, FloorThick, h / 2), 1);
					Solid(made, new Vector3(0, FloorThick / 2, 0), new Vector3(shape.Wide, FloorThick, h));
					break;
				case Deck:
					MakeDeck(made, body, w, h);
					break;
				case Door:
					MakeDoorway(made, body, w, h);
					break;
				case Ladder:
					MakeLadder(made, body, h);
					break;
				case Flag:
					body.Slab(new Vector3(-w, 0, -h / 2), new Vector3(w, FlagThick, h / 2), 1, true);
					break;
				default:
					body.Slab(new Vector3(-w, 0, -WallThick / 2), new Vector3(w, h, WallThick / 2), 2);
					Trim(body, -w, w, shape.Kind == Half ? h : 0);
					Solid(made, new Vector3(0, h / 2, 0), new Vector3(shape.Wide, h, WallThick));
					break;
			}
			Material main = shape.IsFlag ? FlagPaint(FlagPicture(shape.Look, part)) : Paints.Get(shape.Look), edge = Paints.Edge(shape.IsLadder ? shape.Look : shape.IsFlat ? "dark" : shape.Look);
			body.Finish(made, main, edge);
			return made;
		}

		static Material FlagPaint(Texture picture)
		{
			Material paint = new Material(Shader.Find("KSP/Diffuse") ?? Shader.Find("Standard")) { name = "InteriorBuilder flag", mainTexture = picture };
			return paint;
		}

		// A strip along the bottom of a wall, and on top of a low one
		static void Trim(Shape body, float left, float right, float top)
		{
			float thick = WallThick / 2 + 0.006f;
			body.Box(new Vector3(left, 0, -thick), new Vector3(right, 0.05f, thick));
			if (top > 0) body.Box(new Vector3(left, top, -thick - 0.006f), new Vector3(right, top + 0.02f, thick + 0.006f));
		}

		static void Solid(GameObject made, Vector3 center, Vector3 size)
		{
			GameObject holder = new GameObject("InteriorBuilder solid") { layer = Kerbals };
			holder.transform.SetParent(made.transform, false);
			BoxCollider box = holder.AddComponent<BoxCollider>();
			box.center = center;
			box.size = size;
		}

		// The gap is at the back, so against a wall it leaves room for a ladder on that wall
		static void MakeDeck(GameObject made, Shape body, float w, float h)
		{
			float back = -h / 2, front = h / 2;
			if (w * 2 < Gap + 0.1f || h < Gap + 0.1f)
			{
				body.Slab(new Vector3(-w, 0, back), new Vector3(w, FloorThick, front), 1);
				Solid(made, new Vector3(0, FloorThick / 2, 0), new Vector3(w * 2, FloorThick, h));
				return;
			}
			float g = Gap / 2, deep = back + Gap;
			Vector3[,] slabs =
			{
				{ new Vector3(-w, 0, deep), new Vector3(w, FloorThick, front) },
				{ new Vector3(-w, 0, back), new Vector3(-g, FloorThick, deep) },
				{ new Vector3(g, 0, back), new Vector3(w, FloorThick, deep) }
			};
			for (int i = 0; i < 3; ++i)
			{
				body.Slab(slabs[i, 0], slabs[i, 1], 1);
				Solid(made, (slabs[i, 0] + slabs[i, 1]) / 2, slabs[i, 1] - slabs[i, 0]);
			}
			const float rim = 0.02f, up = 0.004f;
			body.Box(new Vector3(-g - rim, -up, deep), new Vector3(g + rim, FloorThick + up, deep + rim));
			body.Box(new Vector3(-g - rim, -up, back), new Vector3(-g, FloorThick + up, deep));
			body.Box(new Vector3(g, -up, back), new Vector3(g + rim, FloorThick + up, deep));
		}

		static void MakeDoorway(GameObject made, Shape body, float w, float h)
		{
			float half = Mathf.Min(0.32f, w - 0.06f), high = Mathf.Min(0.98f, h - 0.05f), thick = WallThick / 2, frame = 0.035f, out_ = thick + 0.012f;
			if (half < 0.15f || high < 0.3f)
			{
				body.Slab(new Vector3(-w, 0, -thick), new Vector3(w, h, thick), 2);
				Trim(body, -w, w, 0);
				Solid(made, new Vector3(0, h / 2, 0), new Vector3(w * 2, h, WallThick));
				return;
			}
			Vector3[,] slabs =
			{
				{ new Vector3(-w, 0, -thick), new Vector3(-half, h, thick) },
				{ new Vector3(half, 0, -thick), new Vector3(w, h, thick) },
				{ new Vector3(-half, high, -thick), new Vector3(half, h, thick) }
			};
			for (int i = 0; i < 3; ++i)
			{
				body.Slab(slabs[i, 0], slabs[i, 1], 2);
				Solid(made, (slabs[i, 0] + slabs[i, 1]) / 2, slabs[i, 1] - slabs[i, 0]);
			}
			Trim(body, -w, -half - frame + 0.004f, 0);
			Trim(body, half + frame - 0.004f, w, 0);
			body.Box(new Vector3(-half - frame, 0, -out_), new Vector3(-half + 0.004f, high + frame, out_));
			body.Box(new Vector3(half - 0.004f, 0, -out_), new Vector3(half + frame, high + frame, out_));
			body.Box(new Vector3(-half, high - 0.004f, -out_), new Vector3(half, high + frame, out_));
		}

		// Two rails and rungs, held off the wall behind it
		static void MakeLadder(GameObject made, Shape body, float h)
		{
			const float away = 0.09f, x = LadderWide / 2;
			for (int side = -1; side <= 1; side += 2)
			{
				body.Tube(new Vector3(side * x, 0, away), new Vector3(side * x, h, away), 0.015f, false);
				for (float y = Mathf.Min(0.15f, h / 2); y < h; y += Mathf.Max(0.5f, (h - 0.3f) / Mathf.Max(1, Mathf.Round((h - 0.3f) / 0.9f)))) body.Tube(new Vector3(side * x, y, 0), new Vector3(side * x, y, away), 0.009f, false);
			}
			int rungs = Mathf.Max(1, Mathf.RoundToInt(h / Rung));
			for (int i = 0; i < rungs; ++i)
			{
				float y = (i + 0.5f) * h / rungs;
				body.Tube(new Vector3(-x, y, away), new Vector3(x, y, away), 0.011f, true);
			}
			// Where kerbals can hold on. It goes on above the top rung: that way they can climb all the way out through
			// a floor and hang there until they step off, instead of dropping back down the hole.
			const float above = 0.5f;
			GameObject hold = new GameObject(LadderName) { layer = Kerbals, tag = "Ladder" };
			hold.transform.SetParent(made.transform, false);
			BoxCollider box = hold.AddComponent<BoxCollider>();
			box.isTrigger = true;
			box.center = new Vector3(0, (h + above + 0.04f) / 2, 0.08f);
			box.size = new Vector3(LadderWide, h + above - 0.04f, 0.16f);
		}

		// In flight FreeIva does the climbing. This tells it the ladder is one.
		public static void Rig(InternalProp prop, string name = LadderName)
		{
			ConfigNode node = new ConfigNode("MODULE");
			node.AddValue("name", "HandRail");
			node.AddValue("transformName", name);
			prop.AddModule(node);
		}

		// Collects boxes and tubes: the main surface in one paint, the edges in another
		class Shape
		{
			readonly List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
			readonly List<Vector2> uv = new List<Vector2>();
			readonly List<int> main = new List<int>(), edge = new List<int>();

			// A plate whose two big sides (along "thin": 0 x, 1 y, 2 z) are the main surface. One metre of it is one picture.
			public void Slab(Vector3 low, Vector3 high, int thin, bool whole = false)
			{
				for (int axis = 0; axis < 3; ++axis) for (int side = 0; side < 2; ++side) Side(low, high, axis, side == 1, axis == thin ? main : edge, whole && axis == thin);
			}

			public void Box(Vector3 low, Vector3 high) { for (int axis = 0; axis < 3; ++axis) for (int side = 0; side < 2; ++side) Side(low, high, axis, side == 1, edge, false); }

			void Side(Vector3 low, Vector3 high, int axis, bool isHigh, List<int> to, bool whole)
			{
				Vector3 normal = Vector3.zero;
				normal[axis] = isHigh ? 1 : -1;
				// up on the picture is up, or to the back for something lying down
				Vector3 up = axis == 1 ? Vector3.forward : Vector3.up, right = Vector3.Cross(up, normal);
				if (axis == 1 && !isHigh) right = Vector3.Cross(up, normal);
				Vector3 center = (low + high) / 2, half = (high - low) / 2;
				float across = Mathf.Abs(Vector3.Dot(half, right)), along = Mathf.Abs(Vector3.Dot(half, up));
				Vector3 middle = center + Vector3.Scale(normal, half);
				int first = points.Count;
				for (int i = 0; i < 4; ++i)
				{
					float x = i == 0 || i == 3 ? -1 : 1, y = i < 2 ? -1 : 1;
					Vector3 at = middle + right * across * x + up * along * y;
					points.Add(at);
					normals.Add(normal);
					uv.Add(whole ? new Vector2(isHigh ? (1 - x) / 2 : (x + 1) / 2, isHigh ? (y + 1) / 2 : (y + 1) / 2) : new Vector2(Vector3.Dot(at, right), Vector3.Dot(at, up)));
				}
				Quad(to, first, normal);
			}

			void Quad(List<int> to, int first, Vector3 normal)
			{
				bool isRight = Vector3.Dot(Vector3.Cross(points[first + 1] - points[first], points[first + 2] - points[first]), normal) > 0;
				to.AddRange(isRight ? new[] { first, first + 1, first + 2, first, first + 2, first + 3 } : new[] { first, first + 2, first + 1, first, first + 3, first + 2 });
			}

			public void Tube(Vector3 from, Vector3 to, float radius, bool isMain)
			{
				const int sides = 10;
				Vector3 along = (to - from).normalized, one = Vector3.Cross(along, Mathf.Abs(along.y) < 0.9f ? Vector3.up : Vector3.right).normalized, two = Vector3.Cross(along, one);
				int first = points.Count;
				float length = (to - from).magnitude;
				for (int i = 0; i <= sides; ++i)
				{
					float a = i * 2 * Mathf.PI / sides;
					Vector3 away = one * Mathf.Cos(a) + two * Mathf.Sin(a);
					points.Add(from + away * radius);
					points.Add(to + away * radius);
					normals.Add(away);
					normals.Add(away);
					uv.Add(new Vector2(i * 0.02f, 0));
					uv.Add(new Vector2(i * 0.02f, length));
				}
				List<int> into = isMain ? main : edge;
				for (int i = 0; i < sides; ++i)
				{
					int a = first + i * 2;
					into.AddRange(new[] { a, a + 1, a + 2, a + 1, a + 3, a + 2 });
				}
				// closed ends
				for (int end = 0; end < 2; ++end)
				{
					int start = points.Count;
					Vector3 normal = end == 0 ? -along : along;
					for (int i = 0; i < sides; ++i)
					{
						points.Add(points[first + i * 2 + end]);
						normals.Add(normal);
						uv.Add(Vector2.zero);
					}
					for (int i = 2; i < sides; ++i) into.AddRange(end == 0 ? new[] { start, start + i - 1, start + i } : new[] { start, start + i, start + i - 1 });
				}
			}

			public void Finish(GameObject made, Material mainPaint, Material edgePaint)
			{
				Mesh mesh = new Mesh { name = "InteriorBuilder " + made.name };
				mesh.SetVertices(points);
				mesh.SetNormals(normals);
				mesh.SetUVs(0, uv);
				mesh.subMeshCount = 2;
				mesh.SetTriangles(main, 0);
				mesh.SetTriangles(edge, 1);
				mesh.RecalculateBounds();
				mesh.RecalculateTangents();
				made.AddComponent<MeshFilter>().sharedMesh = mesh;
				made.AddComponent<MeshRenderer>().sharedMaterials = new[] { mainPaint, edgePaint };
			}
		}
	}

	// Paints for floors and walls, drawn by the mod itself. Each picture covers one metre and carries on seamlessly.
	public static class Paints
	{
		const int Size = 512;
		static readonly Dictionary<string, Material> known = new Dictionary<string, Material>();

		static Shader Shiny { get { return Shader.Find("KSP/Bumped Specular") ?? Shader.Find("KSP/Specular") ?? Shader.Find("Standard"); } }

		public static Material Get(string look)
		{
			Material paint;
			if (known.TryGetValue(look, out paint) && paint != null) return paint;
			Color[] colors = new Color[Size * Size];
			float[] heights = new float[Size * Size];
			float shine = 0.15f, bumps = 1;
			Draw(look, colors, heights, ref shine, ref bumps);
			Texture2D picture = new Texture2D(Size, Size, TextureFormat.RGBA32, true) { name = "InteriorBuilder " + look, anisoLevel = 8, wrapMode = TextureWrapMode.Repeat };
			picture.SetPixels(colors);
			picture.Apply(true, false);
			paint = new Material(Shiny) { name = "InteriorBuilder " + look, mainTexture = picture };
			if (paint.HasProperty("_BumpMap")) paint.SetTexture("_BumpMap", Bumps(heights, bumps));
			if (paint.HasProperty("_SpecColor")) paint.SetColor("_SpecColor", new Color(shine, shine, shine, 1));
			if (paint.HasProperty("_Shininess")) paint.SetFloat("_Shininess", 0.25f);
			known[look] = paint;
			return paint;
		}

		// One plain colour for edges, frames and ladders
		public static Material Edge(string look)
		{
			string key = "edge " + look;
			Material paint;
			if (known.TryGetValue(key, out paint) && paint != null) return paint;
			Color color = new Color(0.78f, 0.78f, 0.77f);
			if (look == "dark" || look == "padded") color = new Color(0.20f, 0.21f, 0.22f);
			else if (look == "grey" || look == "steel") color = new Color(0.47f, 0.48f, 0.50f);
			else if (look == "wood") color = new Color(0.29f, 0.19f, 0.12f);
			else if (look == "yellow") color = new Color(0.72f, 0.53f, 0.08f);
			else if (look == "cream") color = new Color(0.40f, 0.38f, 0.33f);
			color.a = 0.6f;
			Texture2D picture = new Texture2D(4, 4, TextureFormat.RGBA32, false) { name = "InteriorBuilder " + key };
			Color[] all = new Color[16];
			for (int i = 0; i < 16; ++i) all[i] = color;
			picture.SetPixels(all);
			picture.Apply(false, false);
			Shader shader = Shader.Find("KSP/Specular") ?? Shader.Find("Standard");
			paint = new Material(shader) { name = "InteriorBuilder " + key, mainTexture = picture };
			if (paint.HasProperty("_SpecColor")) paint.SetColor("_SpecColor", new Color(0.3f, 0.3f, 0.3f, 1));
			if (paint.HasProperty("_Shininess")) paint.SetFloat("_Shininess", 0.3f);
			known[key] = paint;
			return paint;
		}

		// A lamp: bright whatever the light is like
		public static Material Glow
		{
			get
			{
				Material paint;
				if (known.TryGetValue("glow", out paint) && paint != null) return paint;
				Texture2D picture = new Texture2D(4, 4, TextureFormat.RGBA32, false) { name = "InteriorBuilder glow" };
				Color[] all = new Color[16];
				for (int i = 0; i < 16; ++i) all[i] = new Color(1, 0.99f, 0.95f, 1);
				picture.SetPixels(all);
				picture.Apply(false, false);
				paint = new Material(Shader.Find("KSP/Unlit") ?? Shader.Find("Unlit/Texture") ?? Shader.Find("KSP/Diffuse")) { name = "InteriorBuilder glow", mainTexture = picture };
				known["glow"] = paint;
				return paint;
			}
		}

		// Random but repeating, 0 to 1
		static float Noise(int x, int y, int cell, int seed)
		{
			int cells = Mathf.Max(1, Size / cell);
			float fx = x / (float)cell, fy = y / (float)cell;
			int ix = (int)fx, iy = (int)fy;
			fx -= ix;
			fy -= iy;
			fx = fx * fx * (3 - 2 * fx);
			fy = fy * fy * (3 - 2 * fy);
			return Mathf.Lerp(Mathf.Lerp(Dot(ix % cells, iy % cells, seed), Dot((ix + 1) % cells, iy % cells, seed), fx), Mathf.Lerp(Dot(ix % cells, (iy + 1) % cells, seed), Dot((ix + 1) % cells, (iy + 1) % cells, seed), fx), fy);
		}

		static float Dot(int x, int y, int seed)
		{
			unchecked
			{
				uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
				h = (h ^ (h >> 13)) * 1274126177;
				return ((h ^ (h >> 16)) & 0xffff) / 65535f;
			}
		}

		// How far to the nearest line of a grid
		static float ToLine(int p, int every) { int r = p % every; return Mathf.Min(r + 0.5f, every - r - 0.5f); }

		static void Draw(string look, Color[] colors, float[] heights, ref float shine, ref float bumps)
		{
			for (int y = 0; y < Size; ++y)
			{
				for (int x = 0; x < Size; ++x)
				{
					Color color;
					float height = 0, gloss = 0.4f, fine = Dot(x, y, 1), soft = Noise(x, y, 64, 2) * 0.6f + Noise(x, y, 16, 3) * 0.4f;
					switch (look)
					{
						case "carpet":
						{
							// little loops in rows
							float loop = Mathf.Abs(Mathf.Sin(x * Mathf.PI / 4)) * Mathf.Abs(Mathf.Sin((y + (x / 4 % 2) * 2) * Mathf.PI / 4));
							height = loop * 0.5f + fine * 0.3f;
							color = new Color(0.27f, 0.42f, 0.60f) * (0.72f + 0.38f * loop + 0.16f * (fine - 0.5f) + 0.12f * (soft - 0.5f));
							gloss = 0.05f;
							break;
						}
						case "grip":
						{
							// ribs to stand on
							float rib = Mathf.Clamp01((ToLine(x, 32) - 5) / 3);
							height = rib;
							color = new Color(0.20f, 0.205f, 0.21f) * (0.75f + 0.35f * rib + 0.10f * (fine - 0.5f) + 0.10f * (soft - 0.5f));
							gloss = 0.12f;
							break;
						}
						case "steel":
						{
							// tread plate: short raised bars, every other one turned
							int cx = x / 32, cy = y / 32;
							float u = x % 32 - 15.5f, v = y % 32 - 15.5f;
							bool turned = (cx + cy) % 2 == 0;
							float a = (u + v) * 0.7071f * (turned ? 1 : 0) + (u - v) * 0.7071f * (turned ? 0 : 1), b = (u - v) * 0.7071f * (turned ? 1 : 0) + (u + v) * 0.7071f * (turned ? 0 : 1);
							float bar = Mathf.Clamp01(1 - Mathf.Sqrt(a * a / 169f + b * b / 14f)) * 2;
							height = Mathf.Clamp01(bar);
							color = new Color(0.50f, 0.51f, 0.53f) * (0.86f + 0.22f * height + 0.07f * (fine - 0.5f) + 0.16f * (soft - 0.5f));
							gloss = 0.8f;
							break;
						}
						case "wood":
						{
							int plank = x / 64;
							float shift = Dot(plank, 0, 7) * Size, edge = ToLine(x, 64), end = Mathf.Abs(Mathf.Repeat(y + shift, Size) - 256);
							float grain = Noise(x, (int)Mathf.Repeat(y * 0.125f + shift, Size), 4, 8 + plank) * 0.6f + Noise(x, (int)Mathf.Repeat(y * 0.25f, Size), 8, 9) * 0.4f;
							bool isGap = edge < 1.2f || end < 1.2f;
							height = isGap ? 0 : 1;
							color = Color.Lerp(new Color(0.36f, 0.23f, 0.13f), new Color(0.50f, 0.34f, 0.20f), grain) * (0.86f + 0.24f * Dot(plank, 3, 5)) * (isGap ? 0.4f : 1);
							gloss = 0.35f;
							break;
						}
						case "padded": case "cream":
						{
							// quilted diamonds
							float a = Mathf.Repeat(x + y, 128) - 64, b = Mathf.Repeat(x - y + Size, 128) - 64;
							float dome = Mathf.Cos(a / 64 * Mathf.PI / 2) * Mathf.Cos(b / 64 * Mathf.PI / 2), seam = Mathf.Min(64 - Mathf.Abs(a), 64 - Mathf.Abs(b));
							height = Mathf.Pow(Mathf.Clamp01(dome), 0.4f);
							color = (look == "cream" ? new Color(0.80f, 0.75f, 0.60f) : new Color(0.28f, 0.38f, 0.50f)) * (seam < 1.6f ? 0.45f : 0.70f + 0.34f * height + 0.08f * (fine - 0.5f));
							gloss = 0.2f;
							break;
						}
						case "smooth":
						{
							// plain off-white paint, no lines at all
							color = new Color(0.86f, 0.855f, 0.83f) * (0.985f + 0.02f * (fine - 0.5f) + 0.03f * (soft - 0.5f));
							height = 0.5f;
							gloss = 0.35f;
							break;
						}
						case "slate":
						{
							// plain dark blue-grey deck, a little rough
							color = new Color(0.29f, 0.32f, 0.36f) * (0.97f + 0.06f * (fine - 0.5f) + 0.06f * (soft - 0.5f));
							height = 0.45f + 0.1f * fine;
							gloss = 0.25f;
							break;
						}
						case "hazard":
						{
							// black and yellow, a little worn
							float stripe = Mathf.Repeat(x + y, 64);
							bool isYellow = stripe < 32;
							float worn = soft > 0.72f && fine > 0.55f ? 0.75f : 1;
							color = (isYellow ? new Color(0.80f, 0.62f, 0.10f) : new Color(0.13f, 0.13f, 0.13f)) * worn * (0.97f + 0.05f * (fine - 0.5f));
							height = 0.5f;
							gloss = 0.25f;
							break;
						}
						default:
						{
							// painted panels, half a metre each, with a screw in every corner
							float lx = ToLine(x, 256), ly = ToLine(y, 256), line = Mathf.Min(lx, ly);
							float screw = new Vector2(lx - 14, ly - 14).magnitude;
							height = line < 1.8f ? 0 : line < 4 ? 0.7f : screw < 3.4f ? 0.6f : 1;
							color = (look == "grey" ? new Color(0.46f, 0.47f, 0.49f) : new Color(0.88f, 0.88f, 0.86f)) * (0.97f + 0.04f * (fine - 0.5f) + 0.07f * (soft - 0.5f));
							if (line < 1.8f) color *= 0.42f; else if (line < 4) color *= 0.86f;
							if (screw < 3.4f) color *= screw < 1.2f ? 0.5f : 0.78f;
							gloss = 0.45f;
							break;
						}
					}
					color.a = gloss;
					colors[y * Size + x] = color;
					heights[y * Size + x] = height;
				}
			}
			if (look == "steel") shine = 0.45f;
			if (look == "padded" || look == "cream") bumps = 5;
			if (look == "grip" || look == "steel") bumps = 1.6f;
		}

		// The kind of picture the game's shaders read bumps from
		static Texture2D Bumps(float[] heights, float strength)
		{
			Color32[] colors = new Color32[heights.Length];
			for (int y = 0; y < Size; ++y)
			{
				for (int x = 0; x < Size; ++x)
				{
					float dx = heights[y * Size + (x + 1) % Size] - heights[y * Size + (x + Size - 1) % Size], dy = heights[(y + 1) % Size * Size + x] - heights[(y + Size - 1) % Size * Size + x];
					Vector3 normal = new Vector3(-dx * strength, -dy * strength, 1).normalized;
					byte g = (byte)Mathf.RoundToInt((normal.y * 0.5f + 0.5f) * 255);
					colors[y * Size + x] = new Color32(g, g, g, (byte)Mathf.RoundToInt((normal.x * 0.5f + 0.5f) * 255));
				}
			}
			Texture2D texture = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true) { name = "InteriorBuilder bumps", anisoLevel = 4, wrapMode = TextureWrapMode.Repeat };
			texture.SetPixels32(colors);
			texture.Apply(true, true);
			return texture;
		}
	}
}
