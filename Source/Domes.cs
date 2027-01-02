// The Station Parts domes. FreeIva gives them a walkway under the glass, around the building in the middle, but three things are off:
//  - The building's walls only have an inside, so from the walkway you look right through them into the rooms. Its interior comes with a
//    mask in the shape of the building, which FreeIva only uses for looking in from outside of the ship. With a copy of that mask, the
//    building of the part itself shows instead of the rooms. Where there's a door, both get an opening.
//  - Sides where the airlock is switched off still have a hatch: FreeIva hides it, and then shows it again when it looks for the part next door.
//  - In the hangar there's no ship around the cabins, so everything outside of the building is black. There the part itself is shown as well.

using System;
using System.Collections.Generic;
using System.Reflection;
using FreeIva;
using UnityEngine;

namespace FreeBuildIVA
{
	static partial class Domes
	{
		public const int OutsideLayer = 0;
		const string MaskName = Own + " mask";
		const string TunnelName = "shell"; // what FreeIva put between the doors and the outside of the building, if anything
		const float Furthest = 0.8f; // from a door to the outside of the building
		const float Corner = 0.07f; // doors have round corners
		const float Around = 0.5f;
		const float Doorstep = 0.435f; // where the greenhouse's painted doors are, from the middle
		const float Rim = 0.025f; // the doorway in the wall is this much wider than the door

		// interior, and the mask of the building in it (none in the empty one)
		static readonly Dictionary<string, string> buildings = new Dictionary<string, string>
		{
			{ "sspx-dome-habitation-5-1-iva", "HabMask" },
			{ "sspx-dome-greenhouse-5-1-iva", "GreenhouseDomeMask" },
			{ "sspx-dome-cupola-5-1-iva", "CupolaMask" },
			{ "FreeIva_sspx-dome-5-1-iva", null },
			{ Demeter, "GreenhouseBlocker" }, // not a dome, but it has a walkway around its rooms as well
		};
		static Material maskLook;

		// FreeIva draws the cabin you're in before anything else, and its own masks after that. These have to come first.
		static Material MaskLook { get { return maskLook != null ? maskLook : maskLook = new Material(Utils.GetDepthMaskCullingMaterial()) { renderQueue = InternalModuleFreeIva.CURRENT_PART_RENDER_QUEUE - 1 }; } }

		static readonly Dictionary<string, Mesh> masks = new Dictionary<string, Mesh>();

		public static bool IsDome(InternalModel model) { return model != null && model.internalName != null && buildings.ContainsKey(model.internalName); }

		// ---- the building ----

		public static void CloseWalls(InternalModel model, Part part)
		{
			if (!IsDome(model)) return;
			foreach (Transform child in model.transform) if (child.name.StartsWith(Own, StringComparison.Ordinal)) return;
			string name = buildings[model.internalName];
			if (name != null)
			{
				Mesh mesh;
				if (!masks.TryGetValue(model.internalName, out mesh) || mesh == null)
				{
					MeshFilter from = null;
					foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true)) if (filter.name == name) { from = filter; break; }
					if (from == null || from.sharedMesh == null || !from.sharedMesh.isReadable) return;
					masks[model.internalName] = mesh = Make(model, from);
				}
				Show(model, MaskName, mesh, MaskLook, 20);
			}
			FitDoors(model, part);
		}

		// From something in the cabin to the cabin itself. Not by way of the world: a ship can be so far out that millimetres get lost.
		internal static Matrix4x4 Within(Transform from, Transform top)
		{
			Matrix4x4 all = Matrix4x4.identity;
			for (Transform t = from; t != null && t != top; t = t.parent) all = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale) * all;
			return all;
		}

		static Mesh Make(InternalModel model, MeshFilter from)
		{
			Matrix4x4 toModel = Within(from.transform, model.transform);
			Mesh cut = Cut(from.sharedMesh, toModel, Openings(model), false, model.internalName == Demeter); // (its floor comes up to the doors)
			Vector3[] points = cut.vertices;
			for (int i = 0; i < points.Length; ++i) points[i] = toModel.MultiplyPoint3x4(points[i]);
			int[] triangles = cut.triangles;
			// It has to be seen from the walkway, and not from the rooms. FreeIva's shader draws what faces you, like any other.
			float volume = 0;
			for (int i = 0; i < triangles.Length; i += 3) volume += Vector3.Dot(points[triangles[i]], Vector3.Cross(points[triangles[i + 1]], points[triangles[i + 2]]));
			if (volume < 0) Array.Reverse(triangles);
			if (model.internalName == Demeter) triangles = AlongWalkway(points, triangles);
			Mesh mesh = new Mesh { name = from.sharedMesh.name + " with doors", vertices = points, triangles = triangles };
			mesh.RecalculateBounds();
			UnityEngine.Object.Destroy(cut);
			return mesh;
		}

		// ---- its doors ----

		class Door
		{
			public List<Plane> Opening;
			public Vector3 Middle, Away; // of the door, and from there to the walkway
			public float Deep; // to the outside of the building
			public readonly Vector3[] Ways = new Vector3[2]; // the two directions along the door, and how far the opening goes each way
			public readonly float[] Low = new float[2], High = new float[2];
			public bool HasTunnel; // FreeIva already closed what's in between
			public Vector3 Frame;
			public readonly float[] FrameSize = new float[2], FrameEdge = new float[2];
		}

		static readonly Dictionary<string, List<Door>> doors = new Dictionary<string, List<Door>>();
		static readonly Dictionary<string, List<List<Plane>>> openings = new Dictionary<string, List<List<Plane>>>();

		// What's between the building's doors and the walkway, in the cabin's own space
		static List<List<Plane>> Openings(InternalModel model)
		{
			List<List<Plane>> found;
			if (openings.TryGetValue(model.internalName, out found)) return found;
			openings.Add(model.internalName, found = new List<List<Plane>>());
			if (model.internalName == Demeter) found.AddRange(Gates());
			else foreach (Door door in DoorsOf(model)) found.Add(door.Opening);
			return found;
		}

		static List<Door> DoorsOf(InternalModel model)
		{
			List<Door> found;
			if (doors.TryGetValue(model.internalName, out found)) return found;
			doors.Add(model.internalName, found = new List<Door>());
			string name = buildings[model.internalName];
			InternalModel usual = PartLoader.GetInternalPart(model.internalName); // with its doors shut, and nothing moved
			if (usual != null) model = usual;
			if (name == null) return found;
			Vector3[] tunnel = null;
			List<Vector3[]> walls = new List<Vector3[]>();
			foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
			{
				if (filter.name != name && filter.name != TunnelName || filter.sharedMesh == null || !filter.sharedMesh.isReadable) continue;
				Matrix4x4 toModel = Within(filter.transform, model.transform);
				Vector3[] points = filter.sharedMesh.vertices;
				for (int i = 0; i < points.Length; ++i) points[i] = toModel.MultiplyPoint3x4(points[i]);
				if (filter.name == TunnelName) { tunnel = points; continue; }
				int[] triangles = filter.sharedMesh.triangles;
				for (int i = 0; i < triangles.Length; i += 3) walls.Add(new[] { points[triangles[i]], points[triangles[i + 1]], points[triangles[i + 2]] });
			}
			foreach (FreeIvaHatch hatch in model.GetComponentsInChildren<FreeIvaHatch>(true))
			{
				if (!string.IsNullOrEmpty(hatch.attachNodeId) || !string.IsNullOrEmpty(hatch.dockingPortNodeName) || !string.IsNullOrEmpty(hatch.airlockName)) continue;
				Door door = DoorAt(model, hatch, walls, tunnel);
				if (door != null) found.Add(door);
			}
			return found;
		}

		// The space from a door to the outside of the building, or nothing if it only goes from one room into the next
		static Door DoorAt(InternalModel model, FreeIvaHatch hatch, List<Vector3[]> walls, Vector3[] tunnel)
		{
			Transform door = Doorway.DoorOf(hatch);
			MeshFilter panel = door == null ? null : door.GetComponentInChildren<MeshFilter>(true);
			if (panel == null || panel.sharedMesh == null) return null;
			Matrix4x4 toModel = Within(panel.transform, model.transform);
			Bounds box = panel.sharedMesh.bounds;
			Vector3 middle = toModel.MultiplyPoint3x4(box.center);
			Vector3[] sides = new Vector3[3];
			int thin = 0;
			for (int i = 0; i < 3; ++i)
			{
				Vector3 side = Vector3.zero;
				side[i] = box.extents[i];
				sides[i] = toModel.MultiplyVector(side);
				if (sides[i].magnitude < sides[thin].magnitude) thin = i;
			}
			Vector3 away = sides[thin].normalized;
			float ahead = Distance(walls, middle, away), behind = Distance(walls, middle, -away);
			if (Mathf.Min(ahead, behind) > Furthest) return null;
			if (behind < ahead) away = -away;
			ahead = Mathf.Min(ahead, behind);
			if (tunnel == null) ahead = Mathf.Max(ahead, Doorstep - Vector3.Dot(middle, away)); // the frame of the painted door stands out from the wall
			List<Plane> planes = new List<Plane> { new Plane(-away, middle - away * 0.05f), new Plane(away, middle + away * (ahead + (tunnel == null ? 0.08f : 0.25f))) };
			Door made = new Door { Opening = planes, Middle = middle, Away = away, Deep = ahead, HasTunnel = tunnel != null };
			Vector3[] ways = made.Ways;
			float[] low = made.Low, high = made.High;
			Matrix4x4 frame = Within(hatch.transform, model.transform);
			made.Frame = frame.MultiplyPoint3x4(Vector3.zero);
			// the tunnel gets lower on its way out, so only its far end counts
			float end = float.MinValue;
			if (tunnel != null) foreach (Vector3 point in tunnel) end = Mathf.Max(end, Vector3.Dot(point, away));
			for (int i = 0; i < 2; ++i)
			{
				Vector3 side = sides[(thin + 1 + i) % 3];
				ways[i] = side.normalized;
				float at = Vector3.Dot(middle, ways[i]), half = side.magnitude + (tunnel == null ? Rim : 0);
				low[i] = at - half;
				high[i] = at + half;
				Vector3 wide = frame.MultiplyVector(Vector3.forward), tall = frame.MultiplyVector(Vector3.up);
				bool isTall = Mathf.Abs(Vector3.Dot(tall.normalized, ways[i])) > 0.7f;
				made.FrameSize[i] = isTall ? FrameHigh * tall.magnitude : FrameWide * wide.magnitude;
				made.FrameEdge[i] = FrameCorner * (isTall ? tall.magnitude : wide.magnitude);
				if (tunnel == null) continue;
				float first = float.MaxValue, last = float.MinValue;
				foreach (Vector3 point in tunnel)
				{
					if (Vector3.Dot(point, away) < end - 0.02f) continue;
					float far = Vector3.Dot(point, ways[i]);
					first = Mathf.Min(first, far);
					last = Mathf.Max(last, far);
				}
				low[i] = Mathf.Max(low[i], first);
				high[i] = Mathf.Min(high[i], last);
			}
			for (int i = 0; i < 2; ++i)
			{
				planes.Add(new Plane(ways[i], -high[i]));
				planes.Add(new Plane(-ways[i], low[i]));
			}
			for (int corner = 0; corner < 4; ++corner)
			{
				Vector3 a = (corner & 1) == 0 ? ways[0] : -ways[0], b = (corner & 2) == 0 ? ways[1] : -ways[1];
				float far = ((corner & 1) == 0 ? high[0] : -low[0]) + ((corner & 2) == 0 ? high[1] : -low[1]) - Corner;
				planes.Add(new Plane((a + b).normalized, -far / Mathf.Sqrt(2)));
			}
			return made;
		}

		static float Distance(List<Vector3[]> walls, Vector3 from, Vector3 way)
		{
			float nearest = float.MaxValue;
			foreach (Vector3[] wall in walls)
				for (int i = 2; i < wall.Length; ++i)
				{
					Vector3 a = wall[i - 1] - wall[0], b = wall[i] - wall[0], p = Vector3.Cross(way, b);
					float size = Vector3.Dot(a, p);
					if (Mathf.Abs(size) < 1e-9f) continue;
					Vector3 t = from - wall[0], q = Vector3.Cross(t, a);
					float u = Vector3.Dot(t, p) / size, v = Vector3.Dot(way, q) / size, far = Vector3.Dot(b, q) / size;
					if (u >= 0 && v >= 0 && u + v <= 1 && far > 0 && far < nearest) nearest = far;
				}
			return nearest;
		}

		struct Point
		{
			public Vector3 At, Own, Normal; // At is in the cabin's space
			public Vector4 Tangent;
			public Vector2 Look, Light;

			public static Point Between(Point a, Point b, float t)
			{
				return new Point { At = Vector3.Lerp(a.At, b.At, t), Own = Vector3.Lerp(a.Own, b.Own, t), Normal = Vector3.Lerp(a.Normal, b.Normal, t), Tangent = Vector4.Lerp(a.Tangent, b.Tangent, t), Look = Vector2.Lerp(a.Look, b.Look, t), Light = Vector2.Lerp(a.Light, b.Light, t) };
			}
		}

		// The same mesh with those openings in it. The painted doors also have a back, which nobody was meant to see: that goes as well.
		internal static Mesh Cut(Mesh mesh, Matrix4x4 toModel, List<List<Plane>> openings, bool hasBacks, bool keepsShelves = false)
		{
			List<Vector3> points = new List<Vector3>(mesh.vertices), normals = new List<Vector3>(mesh.normals), at = new List<Vector3>();
			List<Vector4> tangents = new List<Vector4>(mesh.tangents);
			List<Vector2> looks = new List<Vector2>(mesh.uv), lights = new List<Vector2>(mesh.uv2);
			foreach (Vector3 point in points) at.Add(toModel.MultiplyPoint3x4(point));
			bool hasNormals = normals.Count == points.Count, hasTangents = tangents.Count == points.Count, hasLooks = looks.Count == points.Count, hasLights = lights.Count == points.Count;
			List<int>[] kept = new List<int>[mesh.subMeshCount];
			for (int part = 0; part < kept.Length; ++part)
			{
				List<int> now = new List<int>(mesh.GetTriangles(part));
				foreach (List<Plane> opening in openings)
				{
					List<int> next = new List<int>(now.Count);
					for (int i = 0; i + 2 < now.Count; i += 3)
					{
						if (hasBacks && IsBack(opening, at[now[i]], at[now[i + 1]], at[now[i + 2]])) continue;
						if (IsClear(opening, at[now[i]], at[now[i + 1]], at[now[i + 2]]) || keepsShelves && !IsWall(opening, at[now[i]], at[now[i + 1]], at[now[i + 2]])) { next.Add(now[i]); next.Add(now[i + 1]); next.Add(now[i + 2]); continue; }
						List<Point> rest = new List<Point>();
						for (int k = 0; k < 3; ++k)
						{
							int n = now[i + k];
							rest.Add(new Point { At = at[n], Own = points[n], Normal = hasNormals ? normals[n] : Vector3.zero, Tangent = hasTangents ? tangents[n] : Vector4.zero, Look = hasLooks ? looks[n] : Vector2.zero, Light = hasLights ? lights[n] : Vector2.zero });
						}
						foreach (Plane plane in opening)
						{
							List<Point> beyond = Side(rest, plane, 1);
							for (int k = 2; k < beyond.Count; ++k)
								foreach (Point corner in new[] { beyond[0], beyond[k - 1], beyond[k] })
								{
									next.Add(points.Count);
									points.Add(corner.Own);
									at.Add(corner.At);
									if (hasNormals) normals.Add(corner.Normal.normalized);
									if (hasTangents) tangents.Add(corner.Tangent);
									if (hasLooks) looks.Add(corner.Look);
									if (hasLights) lights.Add(corner.Light);
								}
							rest = Side(rest, plane, -1);
							if (rest.Count < 3) break;
						}
					}
					now = next;
				}
				kept[part] = now;
			}
			Mesh cut = new Mesh { name = mesh.name };
			if (points.Count > 65535) cut.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
			cut.SetVertices(points);
			if (hasNormals) cut.SetNormals(normals);
			if (hasTangents) cut.SetTangents(tangents);
			if (hasLooks) cut.SetUVs(0, looks);
			if (hasLights) cut.SetUVs(1, lights);
			cut.subMeshCount = kept.Length;
			for (int part = 0; part < kept.Length; ++part) cut.SetTriangles(kept[part], part);
			cut.RecalculateBounds();
			return cut;
		}

		// Half a leaf looks odd, so those go altogether
		static Mesh Clear(Mesh mesh, Vector3[] at, List<List<Plane>> openings)
		{
			Mesh cut = UnityEngine.Object.Instantiate(mesh);
			cut.name = mesh.name;
			for (int part = 0; part < mesh.subMeshCount; ++part)
			{
				List<int> kept = new List<int>();
				int[] triangles = mesh.GetTriangles(part);
				for (int i = 0; i + 2 < triangles.Length; i += 3)
				{
					bool isClear = true;
					foreach (List<Plane> opening in openings) isClear &= IsClear(opening, at[triangles[i]], at[triangles[i + 1]], at[triangles[i + 2]]);
					if (isClear) for (int k = 0; k < 3; ++k) kept.Add(triangles[i + k]);
				}
				cut.SetTriangles(kept, part);
			}
			return cut;
		}

		// Facing the door, right in front of it (the first two planes are the door itself and the far end)
		static bool IsBack(List<Plane> opening, Vector3 a, Vector3 b, Vector3 c)
		{
			if (Vector3.Dot(Vector3.Cross(b - a, c - a).normalized, opening[0].normal) < 0.5f) return false;
			for (int i = 0; i < opening.Count; ++i)
				if (Mathf.Min(opening[i].GetDistanceToPoint(a), Mathf.Min(opening[i].GetDistanceToPoint(b), opening[i].GetDistanceToPoint(c))) > (i < 2 ? 0 : Around)) return false;
			return true;
		}

		// A floor or a shelf that sticks out in front of a door stays
		static bool IsWall(List<Plane> opening, Vector3 a, Vector3 b, Vector3 c)
		{
			return Mathf.Abs(Vector3.Dot(Vector3.Cross(b - a, c - a).normalized, opening[0].normal)) > 0.25f;
		}

		static bool IsClear(List<Plane> opening, Vector3 a, Vector3 b, Vector3 c)
		{
			foreach (Plane plane in opening) if (plane.GetDistanceToPoint(a) >= 0 && plane.GetDistanceToPoint(b) >= 0 && plane.GetDistanceToPoint(c) >= 0) return true;
			return false;
		}

		static List<Point> Side(List<Point> wall, Plane plane, float side)
		{
			List<Point> kept = new List<Point>();
			for (int i = 0; i < wall.Count; ++i)
			{
				Point a = wall[i], b = wall[(i + 1) % wall.Count];
				float da = plane.GetDistanceToPoint(a.At) * side, db = plane.GetDistanceToPoint(b.At) * side;
				if (da >= 0) kept.Add(a);
				if (da > 0 && db < 0 || da < 0 && db > 0) kept.Add(Point.Between(a, b, da / (da - db)));
			}
			return kept;
		}

		// ---- the part's own doors ----

		// The building of the part itself has doors as well, right in front of those of the rooms, and they don't open.
		// So while you're inside they make way, and from outside of the ship everything looks as it did.
		class Skin
		{
			public MeshFilter Filter;
			public Mesh Original, Cut;
		}

		static readonly Quaternion toPart = Quaternion.Euler(90, 0, 180); // how a cabin sits in its part
		static readonly Dictionary<Mesh, Mesh> cuts = new Dictionary<Mesh, Mesh>(); // the same one if there's nothing in the way
		static readonly Dictionary<Part, List<Skin>> open = new Dictionary<Part, List<Skin>>();
		static readonly Dictionary<Part, string> openTo = new Dictionary<Part, string>(); // the sides that had a neighbour then

		// Between two domes, or a dome and another cabin, there's a passage. The part's own airlock is in there: a painted door right behind
		// the doorway, a hatch at the end, the glass of the dome.
		static List<List<Plane>> Passages(InternalModel model, Part part, out string sides)
		{
			List<List<Plane>> found = new List<List<Plane>>();
			sides = "";
			foreach (FreeIvaHatch hatch in SidesOf(model))
			{
				if (!IsJoined(part, hatch)) continue;
				sides += "|" + hatch.attachNodeId;
				found.Add(Passage(model, hatch, -0.1f, 0.42f, -0.012f));
			}
			return found;
		}

		static bool IsJoined(Part part, FreeIvaHatch hatch)
		{
			if (hatch.ConnectedHatch != null) return true;
			AttachNode node = part.FindAttachNode(hatch.attachNodeId);
			Part other = node == null ? null : node.attachedPart;
			return other != null && !HighLogic.LoadedSceneIsFlight && other.partInfo != null && other.partInfo.internalConfig != null && other.partInfo.internalConfig.HasValue("name");
		}

		// The greenhouse has two doors, and at one of them the wall of the room carries on behind it. This goes into the game's own
		// blueprint of the cabin, so the builder and the cabins in flight all have it.
		public static void OpenWalls()
		{
			foreach (InternalModel cabin in PartLoader.Instance.internalParts)
			{
				if (!IsDome(cabin) || cabin.internalName == Demeter || !opened.Add(cabin.internalName)) continue;
				foreach (Door door in DoorsOf(cabin))
					foreach (MeshFilter filter in cabin.GetComponentsInChildren<MeshFilter>(true))
					{
						MeshRenderer look = filter.GetComponent<MeshRenderer>();
						if (look == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable || filter.name == TunnelName || Builder.Room.PropAbove(filter.transform, cabin.transform) != null || Builder.Room.IsMask(look)) continue;
						Matrix4x4 toCabin = Within(filter.transform, cabin.transform);
						Vector3[] at = filter.sharedMesh.vertices;
						for (int i = 0; i < at.Length; ++i) at[i] = toCabin.MultiplyPoint3x4(at[i]);
						int[] triangles = Builder.Pieces.AllTriangles(filter.sharedMesh);
						List<Vector3[]> wall = new List<Vector3[]>();
						for (int i = 0; i + 2 < triangles.Length; i += 3) wall.Add(new[] { at[triangles[i]], at[triangles[i + 1]], at[triangles[i + 2]] });
						if (Distance(wall, door.Middle - door.Away * 0.04f, door.Away) > 0.04f + door.Deep) continue;
						Debug.Log("[FreeBuildIVA] opened the wall at a door of " + cabin.internalName);
						List<Plane> hole = new List<Plane>(); // a bit wider than the sleeve, whose edge covers it. Cut as wide, the wall sticks into it as a bright line
						foreach (Plane side in door.Opening) hole.Add(new Plane(side.normal, side.distance - 0.015f));
						filter.sharedMesh = Cut(filter.sharedMesh, toCabin, new List<List<Plane>> { hole }, false);
					}
			}
		}

		static readonly HashSet<string> opened = new HashSet<string>();

		static List<FreeIvaHatch> SidesOf(InternalModel model)
		{
			return SidesOf(model, true);
		}

		static List<FreeIvaHatch> SidesOf(InternalModel model, bool isThere)
		{
			List<FreeIvaHatch> found = new List<FreeIvaHatch>();
			foreach (FreeIvaHatch hatch in model.GetComponentsInChildren<FreeIvaHatch>(true))
				if (hatch.gameObject.activeInHierarchy == isThere && !string.IsNullOrEmpty(hatch.attachNodeId) && hatch.name.Contains("NF_HTCH_IVA_Cabin") && hatch.attachNodeId != "bottom") found.Add(hatch);
			return found;
		}

		// The space in line with a side door, from so far in front of its frame to so far behind it, and so much wider than the frame
		static List<Plane> Passage(InternalModel model, FreeIvaHatch hatch, float from, float to, float wider)
		{
			Matrix4x4 frame = Within(hatch.transform, model.transform);
			Vector3 middle = frame.MultiplyPoint3x4(Vector3.zero), away = frame.MultiplyVector(Vector3.right).normalized, right = frame.MultiplyVector(Vector3.forward), up = frame.MultiplyVector(Vector3.up);
			float wide = FrameWide * right.magnitude + wider, high = FrameHigh * up.magnitude + wider, cornerWide = FrameCorner * right.magnitude, cornerHigh = FrameCorner * up.magnitude;
			right.Normalize();
			up.Normalize();
			List<Plane> planes = new List<Plane> { new Plane(-away, middle + away * from), new Plane(away, middle + away * to) };
			for (int x = -1; x <= 1; x += 2)
			{
				planes.Add(new Plane(right * x, middle + right * x * wide));
				planes.Add(new Plane(up * x, middle + up * x * high));
				for (int y = -1; y <= 1; y += 2) planes.Add(new Plane((right * x / cornerWide + up * y / cornerHigh).normalized, middle + right * x * wide + up * y * (high - cornerHigh)));
			}
			return planes;
		}

		static readonly Dictionary<string, Mesh> passed = new Dictionary<string, Mesh>();

		static Mesh WithDoors(InternalModel model, MeshFilter filter, Part part)
		{
			Mesh mesh = WithInnerDoors(model, filter, part);
			string sides;
			List<List<Plane>> passages = Passages(model, part, out sides);
			if (passages.Count == 0 || mesh == null || !mesh.isReadable) return mesh;
			string key = mesh.GetInstanceID() + "|" + filter.name + sides;
			Mesh cut;
			if (passed.TryGetValue(key, out cut) && cut != null) return cut;
			Matrix4x4 toModel = Matrix4x4.Rotate(Quaternion.Inverse(toPart)) * Within(filter.transform, part.transform);
			Vector3[] points = mesh.vertices;
			for (int i = 0; i < points.Length; ++i) points[i] = toModel.MultiplyPoint3x4(points[i]);
			return passed[key] = IsInTheWay(points, mesh.triangles, passages) ? Cut(mesh, toModel, passages, false) : mesh;
		}

		static bool IsInTheWay(Vector3[] points, int[] triangles, List<List<Plane>> openings)
		{
			foreach (List<Plane> opening in openings)
				for (int i = 0; i + 2 < triangles.Length; i += 3) if (!IsClear(opening, points[triangles[i]], points[triangles[i + 1]], points[triangles[i + 2]])) return true;
			return false;
		}

		static Mesh WithInnerDoors(InternalModel model, MeshFilter filter, Part part)
		{
			Mesh mesh = filter.sharedMesh;
			if (filter.name.StartsWith("Dome", StringComparison.Ordinal)) return mesh; // the floor and the glass
			if (mesh == withChairs && mesh != null) return withoutChairs; // the cabin has them
			if (model.internalName == Demeter && !IsPlant(filter)) return WithGates(filter, part);
			Mesh cut;
			if (cuts.TryGetValue(mesh, out cut) && cut != null) return cut;
			cut = mesh;
			if (mesh.isReadable)
			{
				List<List<Plane>> openings = Openings(model);
				Matrix4x4 toModel = Matrix4x4.Rotate(Quaternion.Inverse(toPart)) * Within(filter.transform, part.transform);
				Vector3[] points = mesh.vertices;
				for (int i = 0; i < points.Length; ++i) points[i] = toModel.MultiplyPoint3x4(points[i]);
				int[] triangles = mesh.triangles;
				if (IsInTheWay(points, triangles, openings)) cut = IsPlant(filter) ? Clear(mesh, points, openings) : Cut(mesh, toModel, openings, true, filter.name != "HVACMesh"); // (the greenhouse's painted doors are in that one)
			}
			cuts[mesh] = cut;
			return cut;
		}

		// Call this while someone's inside
		public static void OpenDoors(Vessel vessel)
		{
			foreach (Part part in vessel.parts)
			{
				if (!IsDome(part.internalModel)) continue;
				string sides;
				Passages(part.internalModel, part, out sides);
				List<Skin> skins;
				if (open.TryGetValue(part, out skins))
				{
					if (openTo[part] == sides) continue;
					PutBack(skins);
				}
				open[part] = skins = new List<Skin>();
				openTo[part] = sides;
				foreach (MeshFilter filter in OuterCaps.MeshesOf(part))
				{
					Mesh original = filter.sharedMesh, cut = WithDoors(part.internalModel, filter, part);
					if (cut == original) continue;
					filter.sharedMesh = cut;
					skins.Add(new Skin { Filter = filter, Original = original, Cut = cut });
				}
				foreach (Transform chair in part.FindModelTransforms(ChairOutside)) chair.gameObject.SetActive(false);
				HideThings(part, true);
			}
		}

		static void PutBack(List<Skin> skins)
		{
			foreach (Skin skin in skins) OuterCaps.PutBack(skin.Filter, skin.Original, skin.Cut);
		}

		public static void CloseDoors()
		{
			foreach (List<Skin> skins in open.Values) PutBack(skins);
			List<Part> shown = new List<Part>(open.Keys);
			open.Clear();
			foreach (Part part in shown)
			{
				if (part == null) continue;
				ShowChairs(part);
				HideThings(part, false);
			}
		}

		// ---- sides that are switched off ----

		static FieldInfo switchField, choicesField;
		static bool isKnown;

		// FreeIva lets a hatch depend on one of the part's switches. True if this one shouldn't be there now.
		public static bool IsOff(InternalProp prop, Part part)
		{
			if (prop == null || part == null) return false;
			foreach (InternalModule module in prop.GetComponents<InternalModule>())
			{
				if (module.GetType().Name != "B9PSConditionalProp") continue;
				if (!isKnown)
				{
					const BindingFlags own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly;
					switchField = module.GetType().GetField("moduleID", own);
					choicesField = module.GetType().GetField("subtypes", own);
					isKnown = true;
				}
				if (switchField == null || choicesField == null) return false;
				string now = Chosen(part, switchField.GetValue(module) as string);
				string[] choices = choicesField.GetValue(module) as string[];
				if (now != null && choices != null && Array.IndexOf(choices, now) < 0) return true;
			}
			return false;
		}

		static string Chosen(Part part, string id)
		{
			foreach (PartModule module in part.Modules)
			{
				if (module.moduleName != "ModuleB9PartSwitch") continue;
				Type type = module.GetType();
				FieldInfo name = type.GetField("moduleID");
				PropertyInfo chosen = type.GetProperty("CurrentSubtypeName");
				if (name != null && chosen != null && name.GetValue(module) as string == id) return chosen.GetValue(module, null) as string;
			}
			return null;
		}

		public static void TakeOff(InternalModel model, Part part)
		{
			InternalModuleFreeIva module = InternalModuleFreeIva.GetForModel(model);
			foreach (InternalProp prop in model.props)
			{
				if (!IsOff(prop, part)) continue;
				foreach (FreeIvaHatch hatch in prop.GetComponents<FreeIvaHatch>())
				{
					hatch.enabled = false;
					if (module != null) module.Hatches.Remove(hatch);
				}
				prop.gameObject.SetActive(false);
			}
		}

		// ---- the hangar ----

		// The looks of the part itself, with its middle at the middle of what this returns
		public static GameObject Outside(InternalModel cabin, Part part)
		{
			Transform model = part.transform.Find("model");
			if (model == null) return null;
			GameObject copy = new GameObject("InteriorBuilder outside of " + part.partInfo.name) { layer = OutsideLayer };
			MeshRenderer[] all = model.GetComponentsInChildren<MeshRenderer>(true), usual = part.partInfo.partPrefab.transform.Find("model").GetComponentsInChildren<MeshRenderer>(true);
			for (int i = 0; i < all.Length; ++i)
			{
				MeshRenderer from = all[i];
				MeshFilter filter = from.GetComponent<MeshFilter>();
				if (!from.enabled || !from.gameObject.activeInHierarchy || filter == null || filter.sharedMesh == null || from.name == ChairOutside || IsPlant(filter)) continue; // (the cabin has those)
				GameObject piece = new GameObject(from.name) { layer = OutsideLayer };
				piece.transform.SetParent(copy.transform, false);
				piece.transform.localPosition = Quaternion.Inverse(part.transform.rotation) * (from.transform.position - part.transform.position);
				piece.transform.localRotation = Quaternion.Inverse(part.transform.rotation) * from.transform.rotation;
				piece.transform.localScale = from.transform.lossyScale;
				piece.AddComponent<MeshFilter>().sharedMesh = WithDoors(cabin, filter, part);
				// the hangar makes parts see-through at times, but this copy has to stay the way it is
				bool isFaded = from.sharedMaterial != null && from.sharedMaterial.shader.name.EndsWith("(Transparent)", StringComparison.Ordinal) && all.Length == usual.Length && usual[i].name == from.name;
				piece.AddComponent<MeshRenderer>().sharedMaterials = (isFaded ? usual[i] : from).sharedMaterials;
			}
			return copy;
		}
	}
}
