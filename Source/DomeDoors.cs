// The game draws a ship first and its cabins over it, whatever is nearer. Under a dome you see both at once, so:
//  - From the side you see past the frame of a door, into the tube behind it. A plate with a hole for the frame covers that.
//  - The inner doors of the greenhouse are in the wall of the room, a good deal deeper than the doorway in the building, so they'd
//    swing right through it. They move out to the doorway, and a sleeve goes from there to the wall of the room.
//  - Pipes and plants in front of a door have to cover it: the pipes with a mask in their shape, and the plants, with their
//    leaves full of holes, by drawing them with the cabin as well.

using System;
using System.Collections.Generic;
using FreeIva;
using UnityEngine;

namespace FreeBuildIVA
{
	static partial class Domes
	{
		public const string Own = "FreeBuildIVA building"; // what the names of all this start with

		// the frame of a Station Parts cabin door, in its own space: half of its width and height, and its corners
		const float FrameWide = 0.271f, FrameHigh = 0.489f, FrameCorner = 0.12f, FrameHinge = -0.01f;
		const float Beside = 0.3f; // how far the plate goes on around the frame

		static readonly Dictionary<string, Mesh> made = new Dictionary<string, Mesh>();

		// Goes around once, starting at the right
		static Vector3[] Ring(Vector3 middle, Vector3 right, Vector3 up, float wide, float high, float cornerWide, float cornerHigh)
		{
			float w = wide - cornerWide, h = high - cornerHigh;
			return new[]
			{
				middle + right * wide - up * h, middle + right * wide + up * h, middle + right * w + up * high, middle - right * w + up * high,
				middle - right * wide + up * h, middle - right * wide - up * h, middle - right * w - up * high, middle + right * w - up * high
			};
		}

		// The strip between two rings, seen from one side only
		static Mesh Strip(string name, Vector3[] a, Vector3[] b, Func<Vector3, Vector3> toViewer)
		{
			Vector3[] points = new Vector3[a.Length * 4], normals = new Vector3[points.Length];
			int[] triangles = new int[a.Length * 6];
			for (int i = 0; i < a.Length; ++i)
			{
				int next = (i + 1) % a.Length, p = i * 4, t = i * 6;
				points[p] = a[i];
				points[p + 1] = a[next];
				points[p + 2] = b[next];
				points[p + 3] = b[i];
				Vector3 normal = Vector3.Cross(b[next] - a[i], b[i] - a[next]).normalized;
				bool isRight = Vector3.Dot(normal, toViewer((points[p] + points[p + 1] + points[p + 2] + points[p + 3]) / 4)) > 0;
				if (!isRight) normal = -normal;
				for (int k = 0; k < 4; ++k) normals[p + k] = normal;
				// a face shows from the side its corners go around clockwise, which is the side of the cross product
				bool isTurned = Vector3.Dot(Vector3.Cross(points[p + 1] - points[p], points[p + 2] - points[p]), normal) < 0;
				int[] order = isTurned ? new[] { 0, 2, 1, 0, 3, 2 } : new[] { 0, 1, 2, 0, 2, 3 };
				for (int k = 0; k < 6; ++k) triangles[t + k] = p + order[k];
			}
			Mesh mesh = new Mesh { name = name, vertices = points, normals = normals, triangles = triangles, uv = new Vector2[points.Length] };
			mesh.RecalculateBounds();
			return mesh;
		}

		static MeshRenderer Show(InternalModel model, string name, Mesh mesh, Material material, int layer)
		{
			GameObject body = new GameObject(name) { layer = layer };
			body.transform.SetParent(model.transform, false);
			body.AddComponent<MeshFilter>().sharedMesh = mesh;
			MeshRenderer look = body.AddComponent<MeshRenderer>();
			look.sharedMaterial = material;
			look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			look.receiveShadows = false;
			return look;
		}

		static Material sleeveLook;
		static Material SleeveLook { get { return sleeveLook != null ? sleeveLook : sleeveLook = new Material(Shader.Find("KSP/Diffuse")) { name = "FreeBuildIVA sleeve", color = new Color(0.3f, 0.3f, 0.3f), renderQueue = InternalModuleFreeIva.CURRENT_PART_RENDER_QUEUE }; } } // before FreeIva's mask, which cuts through it

		// How far a door moves to be in the outside of the building
		static float Out(Door door) { return Doorstep - Vector3.Dot(door.Frame, door.Away); }

		// The passage ends in a plate that covers what's around it. Seen from a cabin with a bigger doorway, like the MMSEV tubes with
		// their lower floor, that isn't enough: you'd look under it, at the part's own airlock.
		static void Widen(FreeIvaHatch hatch, InternalModel model)
		{
			Transform tube = hatch.tubeTransform;
			MeshRenderer look = tube == null ? null : tube.GetComponentInChildren<MeshRenderer>(true);
			if (look == null) return;
			string key = model.internalName + "|wider " + hatch.attachNodeId;
			Mesh mesh;
			if (!made.TryGetValue(key, out mesh) || mesh == null)
			{
				Matrix4x4 frame = Within(hatch.transform, model.transform);
				float up = frame.MultiplyVector(Vector3.up).z < 0 ? 1 : -1, scale = frame.MultiplyVector(Vector3.up).magnitude;
				float top = 0.66f, low = 0.62f / scale;
				Matrix4x4 toTube = (Within(tube.parent, hatch.transform) * Matrix4x4.TRS(tube.localPosition, tube.localRotation, Vector3.one)).inverse; // it's stretched to where the passage ends
				Vector3 end = Vector3.right * 0.995f;
				Vector3[] inner = Ring(end, Vector3.forward, Vector3.up, 0.43f, 0.64f, 0.27f, 0.25f), outer = Ring(end + Vector3.up * up * (top - low) / 2, Vector3.forward, Vector3.up, 0.5f, (top + low) / 2, 0.2f, 0.2f);
				for (int i = 0; i < inner.Length; ++i) { inner[i] = toTube.MultiplyPoint3x4(inner[i]); outer[i] = toTube.MultiplyPoint3x4(outer[i]); }
				Vector3 away = toTube.MultiplyVector(Vector3.right);
				made[key] = mesh = Strip("wider", inner, outer, at => away);
			}
			GameObject body = new GameObject(Own + " wider") { layer = 16 };
			body.transform.SetParent(tube, false);
			body.AddComponent<MeshFilter>().sharedMesh = mesh;
			MeshRenderer own = body.AddComponent<MeshRenderer>();
			own.sharedMaterial = look.sharedMaterial;
			own.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
		}

		// FreeIva's mask of the whole dome has holes for the side doors, a few millimetres too small: you'd see slits in the passage behind them
		static void ClearMask(InternalModel model)
		{
			List<FreeIvaHatch> sides = SidesOf(model);
			if (sides.Count == 0) return;
			foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
			{
				if (filter.name != "depthMask" || filter.sharedMesh == null || !filter.sharedMesh.isReadable) continue;
				string key = model.internalName + "|mask " + filter.sharedMesh.GetInstanceID();
				List<List<Plane>> holes = new List<List<Plane>>();
				foreach (FreeIvaHatch hatch in sides)
				{
					key += "|" + hatch.attachNodeId;
					holes.Add(Passage(model, hatch, -0.3f, 0.5f, 0.03f));
				}
				Mesh mesh;
				if (!made.TryGetValue(key, out mesh) || mesh == null) made[key] = mesh = Cut(filter.sharedMesh, Within(filter.transform, model.transform), holes, false);
				filter.sharedMesh = mesh;
			}
		}

		// The mask of the dome keeps the cabins outside of it from showing through the glass. It has a hole on every side, also where
		// there's no door.
		static void CloseMask(InternalModel model)
		{
			foreach (FreeIvaHatch hatch in SidesOf(model, false))
			{
				string key = model.internalName + "|lid " + hatch.attachNodeId;
				Mesh lid, rim;
				if (!made.TryGetValue(key, out lid) | !made.TryGetValue(key + " rim", out rim) || lid == null || rim == null)
				{
					Matrix4x4 frame = Within(hatch.transform, model.transform);
					Vector3 middle = frame.MultiplyPoint3x4(Vector3.zero), away = frame.MultiplyVector(Vector3.right).normalized, right = frame.MultiplyVector(Vector3.forward), up = frame.MultiplyVector(Vector3.up);
					float wide = FrameWide * right.magnitude + 0.06f, high = FrameHigh * up.magnitude + 0.06f;
					Vector3[] near = Ring(middle - away * 0.02f, right.normalized, up.normalized, wide, high, 0.02f, 0.02f), far = Ring(middle + away * 0.22f, right.normalized, up.normalized, wide, high, 0.02f, 0.02f);
					Vector3[] point = Ring(middle + away * 0.22f, right.normalized, up.normalized, 0, 0, 0, 0);
					made[key] = lid = Strip("lid", far, point, at => -away);
					made[key + " rim"] = rim = Strip("rim", near, far, at => middle + away * Vector3.Dot(at - middle, away) - at);
				}
				// after the cabin itself, like FreeIva's own
				Show(model, Own + " lid", lid, Utils.GetDepthMaskCullingMaterial(), 20);
				Show(model, Own + " rim", rim, Utils.GetDepthMaskCullingMaterial(), 20);
			}
		}

		static void FitDoors(InternalModel model, Part part)
		{
			ClearMask(model);
			if (model.internalName != Demeter) CloseMask(model);
			if (model.internalName == ChairCabin) SlideDoors(model, part);
			if (model.internalName == Demeter) LineGates(model);
			foreach (FreeIvaHatch hatch in SidesOf(model))
			{
				string key = model.internalName + "|" + hatch.attachNodeId;
				Mesh plate;
				if (!made.TryGetValue(key, out plate) || plate == null)
				{
					Matrix4x4 toModel = Within(hatch.transform, model.transform);
					Vector3 middle = toModel.MultiplyPoint3x4(new Vector3(FrameHinge, 0, 0)), right = toModel.MultiplyVector(Vector3.forward), up = toModel.MultiplyVector(Vector3.up);
					float wide = FrameWide * right.magnitude, high = FrameHigh * up.magnitude, cornerWide = FrameCorner * right.magnitude, cornerHigh = FrameCorner * up.magnitude;
					const float under = 0.012f;
					Vector3[] hole = Ring(middle, right.normalized, up.normalized, wide - under, high - under, cornerWide, cornerHigh);
					Vector3[] edge = Ring(middle, right.normalized, up.normalized, wide + Beside, high + Beside, cornerWide, cornerHigh);
					made[key] = plate = Strip("plate", hole, edge, at => -at); // seen from the middle of the dome
				}
				Show(model, Own + " plate", plate, MaskLook, 20);
				Widen(hatch, model);
			}

			int number = 0;
			if (model.internalName != Demeter) foreach (Door door in DoorsOf(model))
			{
				if (door.HasTunnel) continue;
				foreach (FreeIvaHatch hatch in model.GetComponentsInChildren<FreeIvaHatch>(true))
				{
					Matrix4x4 around = Within(hatch.transform.parent, model.transform);
					Vector3 at = around.MultiplyPoint3x4(hatch.transform.localPosition);
					if (Vector3.Distance(at, door.Frame) < 0.02f) hatch.transform.localPosition = around.inverse.MultiplyPoint3x4(at + door.Away * Out(door));
				}
				string key = model.internalName + "|sleeve " + number++;
				Mesh sleeve, edge;
				if (!made.TryGetValue(key, out sleeve) | !made.TryGetValue(key + " edge", out edge) || sleeve == null || edge == null)
				{
					// a bit narrower than the hole in the building, or its mask would stick through
					float wide = (door.High[0] - door.Low[0]) / 2 - 0.005f, high = (door.High[1] - door.Low[1]) / 2 - 0.005f;
					Vector3 line = door.Away, room = door.Frame + line * 0.01f, wall = door.Frame + line * Out(door);
					Vector3[] inner = Ring(room, door.Ways[0], door.Ways[1], wide, high, Corner, Corner), outer = Ring(wall, door.Ways[0], door.Ways[1], wide, high, Corner, Corner);
					Vector3[] around = Ring(room, door.Ways[0], door.Ways[1], wide + 0.035f, high + 0.035f, Corner, Corner);
					made[key] = sleeve = Strip("sleeve", inner, outer, at => room + line * Vector3.Dot(at - room, line) - at);
					made[key + " edge"] = edge = Strip("sleeve edge", inner, around, at => -line); // so there's no slit between the sleeve and the room
				}
				Show(model, Own + " sleeve", sleeve, SleeveLook, 16);
				Show(model, Own + " sleeve edge", edge, SleeveLook, 16);
			}

			Part usual = part == null || part.partInfo == null ? null : part.partInfo.partPrefab;
			if (usual == null) return;
			Mesh front;
			if (!made.TryGetValue(model.internalName + "|front", out front) || front == null) made[model.internalName + "|front"] = front = InFront(model, usual);
			if (front.vertexCount > 0)
			{
				MeshRenderer look = Show(model, Own + " front", front, MaskLook, 20);
				if (HighLogic.LoadedSceneIsFlight) look.gameObject.AddComponent<UpClose>();
			}
			foreach (MeshFilter filter in usual.FindModelComponents<MeshFilter>())
			{
				if (!IsPlant(filter)) continue;
				Material material;
				Material leaves = filter.GetComponent<MeshRenderer>().sharedMaterial;
				if (!plants.TryGetValue(leaves, out material) || material == null) plants[leaves] = material = new Material(leaves); // FreeIva changes the order things are drawn in
				Transform body = Show(model, Own + " plants", WithDoors(model, filter, usual), material, 16).transform;
				Matrix4x4 place = Matrix4x4.Rotate(Quaternion.Inverse(toPart)) * Within(filter.transform, usual.transform);
				body.localPosition = place.GetColumn(3);
				body.localRotation = place.rotation;
				body.localScale = place.lossyScale;
			}
		}

		static readonly Dictionary<Material, Material> plants = new Dictionary<Material, Material>();

		static bool IsPlant(MeshFilter filter)
		{
			return filter.sharedMesh != null && filter.GetComponent<MeshRenderer>() != null && filter.name.IndexOf("Plant", StringComparison.Ordinal) >= 0;
		}

		// Everything of the part that stands loose on the walkway, or on the deck of the habitation dome. The building has a mask of its own.
		static Mesh InFront(InternalModel model, Part part)
		{
			List<Vector3> points = new List<Vector3>();
			List<int> triangles = new List<int>();
			Quaternion back = Quaternion.Inverse(toPart);
			foreach (MeshFilter filter in part.FindModelComponents<MeshFilter>())
			{
				string name = filter.name;
				bool isDeck = name == "HabitationDomeMesh";
				if (!isDeck && name != "GreenhouseDomeMesh" && name != "HVACMesh" && name != "Cupola" && !name.StartsWith("DomeBase", StringComparison.Ordinal)) continue;
				if (filter.sharedMesh == null || !filter.sharedMesh.isReadable) continue;
				Mesh mesh = WithDoors(model, filter, part);
				Matrix4x4 toHere = Within(filter.transform, part.transform);
				Vector3[] own = mesh.vertices;
				for (int i = 0; i < own.Length; ++i) own[i] = toHere.MultiplyPoint3x4(own[i]);
				foreach (List<int> piece in Loose(own, mesh.triangles))
				{
					Vector3 low = Vector3.one * float.MaxValue, high = -low;
					foreach (int corner in piece) { low = Vector3.Min(low, own[corner]); high = Vector3.Max(high, own[corner]); }
					if (isDeck ? low.y < 0.6f : low.x < 0 && high.x > 0 || low.z < 0.01f && high.z > -0.01f) continue;
					foreach (int corner in piece) { triangles.Add(points.Count); points.Add(back * own[corner]); }
				}
			}
			Mesh front = new Mesh { name = "front" };
			if (points.Count > 65535) front.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
			front.SetVertices(points);
			front.SetTriangles(triangles, 0);
			front.RecalculateBounds();
			return front;
		}

		// The separate things in a mesh, each as the corners of its triangles
		public static List<List<int>> Loose(Vector3[] points, int[] triangles)
		{
			Dictionary<Vector3Int, int> spots = new Dictionary<Vector3Int, int>();
			int[] spot = new int[points.Length];
			for (int i = 0; i < points.Length; ++i)
			{
				Vector3Int at = Vector3Int.RoundToInt(points[i] * 1000);
				if (!spots.TryGetValue(at, out spot[i])) spots.Add(at, spot[i] = spots.Count);
			}
			int[] parent = new int[spots.Count];
			for (int i = 0; i < parent.Length; ++i) parent[i] = i;
			Func<int, int> top = i => { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; };
			for (int i = 0; i + 2 < triangles.Length; i += 3)
			{
				int a = top(spot[triangles[i]]);
				parent[top(spot[triangles[i + 1]])] = a;
				parent[top(spot[triangles[i + 2]])] = a;
			}
			Dictionary<int, List<int>> all = new Dictionary<int, List<int>>();
			for (int i = 0; i + 2 < triangles.Length; i += 3)
			{
				int a = top(spot[triangles[i]]);
				List<int> piece;
				if (!all.TryGetValue(a, out piece)) all.Add(a, piece = new List<int>());
				for (int k = 0; k < 3; ++k) piece.Add(triangles[i + k]);
			}
			return new List<List<int>>(all.Values);
		}
	}

	// The game doesn't draw what's within a hand's width of the camera when it's part of the ship. A pipe that close may not cover
	// anything either, or there would be a hole in the view.
	class UpClose : MonoBehaviour
	{
		const float Size = 0.12f;

		class Cell
		{
			public Bounds Bounds;
			public readonly List<int> Triangles = new List<int>();
		}

		static readonly Dictionary<Mesh, Pieces> known = new Dictionary<Mesh, Pieces>();
		readonly List<int> kept = new List<int>();
		List<Cell> cells;
		bool[] isNear;
		Mesh mesh;

		class Pieces
		{
			public readonly List<Vector3> Points = new List<Vector3>();
			public readonly List<Cell> Cells = new List<Cell>();
			readonly Dictionary<Vector3Int, Cell> all = new Dictionary<Vector3Int, Cell>();

			// Long pipes have long triangles, and only the bit next to the camera has to go
			public void Add(Vector3 a, Vector3 b, Vector3 c)
			{
				float ab = (a - b).sqrMagnitude, bc = (b - c).sqrMagnitude, ca = (c - a).sqrMagnitude;
				if (Mathf.Max(ab, Mathf.Max(bc, ca)) > Size * Size)
				{
					if (ab >= bc && ab >= ca) { Vector3 m = (a + b) / 2; Add(a, m, c); Add(m, b, c); }
					else if (bc >= ca) { Vector3 m = (b + c) / 2; Add(a, b, m); Add(a, m, c); }
					else { Vector3 m = (c + a) / 2; Add(a, b, m); Add(m, b, c); }
					return;
				}
				Vector3Int at = Vector3Int.FloorToInt((a + b + c) / 3 / Size);
				Cell cell;
				if (!all.TryGetValue(at, out cell)) { all.Add(at, cell = new Cell { Bounds = new Bounds(a, Vector3.zero) }); Cells.Add(cell); }
				foreach (Vector3 corner in new[] { a, b, c })
				{
					cell.Bounds.Encapsulate(corner);
					cell.Triangles.Add(Points.Count);
					Points.Add(corner);
				}
			}
		}

		void Start()
		{
			MeshFilter filter = GetComponent<MeshFilter>();
			Pieces pieces;
			if (!known.TryGetValue(filter.sharedMesh, out pieces))
			{
				known.Add(filter.sharedMesh, pieces = new Pieces());
				Vector3[] points = filter.sharedMesh.vertices;
				int[] triangles = filter.sharedMesh.triangles;
				for (int i = 0; i + 2 < triangles.Length; i += 3) pieces.Add(points[triangles[i]], points[triangles[i + 1]], points[triangles[i + 2]]);
			}
			cells = pieces.Cells;
			isNear = new bool[cells.Count];
			mesh = new Mesh { name = "front", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
			mesh.SetVertices(pieces.Points);
			foreach (Cell cell in cells) kept.AddRange(cell.Triangles);
			mesh.SetTriangles(kept, 0);
			filter.sharedMesh = mesh;
		}

		void OnDestroy() { if (mesh != null) Destroy(mesh); }

		void LateUpdate()
		{
			if (InternalCamera.Instance == null || FlightCamera.fetch == null || FlightCamera.fetch.mainCamera == null || !InternalCamera.Instance.isActive) return;
			Vector3 eye = transform.InverseTransformPoint(InternalCamera.Instance.transform.position);
			if (eye.sqrMagnitude > 16) return;
			float near = FlightCamera.fetch.mainCamera.nearClipPlane * 1.4f; // it's further to the corners of the screen
			bool isChanged = false;
			for (int i = 0; i < isNear.Length; ++i)
			{
				bool now = cells[i].Bounds.SqrDistance(eye) < near * near;
				if (now == isNear[i]) continue;
				isNear[i] = now;
				isChanged = true;
			}
			if (!isChanged) return;
			kept.Clear();
			for (int i = 0; i < isNear.Length; ++i) if (!isNear[i]) kept.AddRange(cells[i].Triangles);
			mesh.SetTriangles(kept, 0, false);
		}
	}
}
