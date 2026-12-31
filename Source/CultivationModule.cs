// The Station Parts cultivation module, 'Demeter'. It's no dome, but it has the same trouble: a walkway with plants under glass, around
// rooms with walls that only have an inside. So it gets the same mask (see Domes.cs), and:
//  - FreeIva puts two hatches in each wall, one in the room and one on the walkway, with nothing in between: you'd see the ground
//    outside through the gap. A sleeve goes from one to the other.
//  - The part itself has a painted hatch and two handrails there, right behind the ones that open. While you're inside they make way.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA
{
	static partial class Domes
	{
		const string Demeter = "sspx-greenhouse-5-1-iva";
		// in the cabin's space: where the hatches are, and the walkway between floor, ceiling and glass
		const float GateHeight = 1.41215f, GateWide = 0.25f, GateHigh = 0.29f, GateCorner = 0.09f, GateIn = 0.67f, GateOut = 0.935f;
		const float WalkLow = 1.69f, WalkHigh = -1.81f, WalkWide = 2.45f;

		// Its two ends are like those of any other module, so those openings are left to OuterCaps
		public static bool ClearsPassages(InternalModel model) { return IsDome(model) && model.internalName != Demeter; }

		static List<Plane> Gate(int side, float from, float to, float wider)
		{
			Vector3 away = Vector3.up * side, middle = new Vector3(0, 0, GateHeight);
			List<Plane> planes = new List<Plane> { new Plane(-away, middle + away * from), new Plane(away, middle + away * to) };
			float wide = GateWide + wider, high = GateHigh + wider;
			for (int x = -1; x <= 1; x += 2)
			{
				planes.Add(new Plane(Vector3.right * x, middle + Vector3.right * x * wide));
				planes.Add(new Plane(Vector3.forward * x, middle + Vector3.forward * x * high));
				for (int z = -1; z <= 1; z += 2) planes.Add(new Plane(new Vector3(x, 0, z).normalized, middle + new Vector3(x * wide, 0, z * (high - GateCorner))));
			}
			return planes;
		}

		static List<List<Plane>> Gates() { return new List<List<Plane>> { Gate(1, 0.6f, 1.0f, 0), Gate(-1, 0.6f, 1.0f, 0) }; }

		// The mask is the shape of the whole part. Only what faces the walkway counts, or you couldn't look in from the next cabin.
		static int[] AlongWalkway(Vector3[] points, int[] triangles)
		{
			List<int> kept = new List<int>();
			for (int i = 0; i + 2 < triangles.Length; i += 3)
			{
				Vector3 a = points[triangles[i]], b = points[triangles[i + 1]], c = points[triangles[i + 2]];
				Vector3 before = (a + b + c) / 3 + Vector3.Cross(b - a, c - a).normalized * 0.04f;
				if (before.z > WalkLow || before.z < WalkHigh || before.x * before.x + before.y * before.y > WalkWide * WalkWide) continue;
				for (int k = 0; k < 3; ++k) kept.Add(triangles[i + k]);
			}
			return kept.ToArray();
		}

		static void LineGates(InternalModel model)
		{
			for (int side = -1; side <= 1; side += 2)
			{
				string key = model.internalName + "|gate " + side;
				Mesh sleeve;
				if (!made.TryGetValue(key, out sleeve) || sleeve == null)
				{
					Vector3 away = Vector3.up * side, middle = new Vector3(0, 0, GateHeight);
					const float under = 0.004f; // or the mask would stick through
					Vector3[] inner = Ring(middle + away * GateIn, Vector3.right, Vector3.forward, GateWide - under, GateHigh - under, GateCorner, GateCorner);
					Vector3[] outer = Ring(middle + away * GateOut, Vector3.right, Vector3.forward, GateWide - under, GateHigh - under, GateCorner, GateCorner);
					made[key] = sleeve = Strip("gate", inner, outer, at => new Vector3(-at.x, 0, GateHeight - at.z));
				}
				Show(model, Own + " gate", sleeve, SleeveLook, 16);
				Show(model, Own + " gate step", Step(side), SleeveLook, 16);
			}
		}

		// The walkway is a bit higher than the bottom of the door, and nothing closes the edge of its floor
		static Mesh Step(int side)
		{
			string key = Demeter + "|step " + side;
			Mesh step;
			if (made.TryGetValue(key, out step) && step != null) return step;
			const float floor = 1.609f, edge = 0.9f, bottom = GateHeight + GateHigh;
			Vector3[] corners = { new Vector3(-GateWide, edge * side, floor), new Vector3(GateWide, edge * side, floor), new Vector3(GateWide - GateCorner, edge * side, bottom), new Vector3(GateCorner - GateWide, edge * side, bottom) };
			step = new Mesh { name = "gate step", vertices = corners, uv = new Vector2[4], normals = new[] { Vector3.down * side, Vector3.down * side, Vector3.down * side, Vector3.down * side } };
			step.triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 };
			made[key] = step;
			return step;
		}

		// The part as it looks from inside
		static Mesh WithGates(MeshFilter filter, Part part)
		{
			Mesh mesh = filter.sharedMesh, cut;
			if (cuts.TryGetValue(mesh, out cut) && cut != null) return cut;
			cut = mesh;
			if (filter.name.StartsWith("CommonHatchOblongInner", StringComparison.Ordinal)) cut = new Mesh { name = mesh.name };
			else if (mesh.isReadable && filter.name == "GreenhouseBase")
			{
				Matrix4x4 toModel = Matrix4x4.Rotate(Quaternion.Inverse(toPart)) * Within(filter.transform, part.transform);
				Vector3[] points = mesh.vertices;
				for (int i = 0; i < points.Length; ++i) points[i] = toModel.MultiplyPoint3x4(points[i]);
				cut = Cut(WithoutRails(mesh, points), toModel, Gates(), false, true);
			}
			cuts[mesh] = cut;
			return cut;
		}

		static Mesh WithoutRails(Mesh mesh, Vector3[] at)
		{
			HashSet<Vector3Int> gone = new HashSet<Vector3Int>();
			List<List<Plane>> before = new List<List<Plane>> { Gate(1, 0.96f, 1.1f, 0), Gate(-1, 0.96f, 1.1f, 0) };
			foreach (List<int> piece in Loose(at, Builder.Pieces.AllTriangles(mesh)))
			{
				Vector3 low = Vector3.one * float.MaxValue, high = -low;
				foreach (int corner in piece) { low = Vector3.Min(low, at[corner]); high = Vector3.Max(high, at[corner]); }
				Vector3 size = high - low;
				if (Mathf.Max(size.x, Mathf.Max(size.y, size.z)) > 1) continue;
				bool isBefore = false;
				foreach (List<Plane> gate in before) for (int i = 0; i + 2 < piece.Count && !isBefore; i += 3) isBefore = !IsClear(gate, at[piece[i]], at[piece[i + 1]], at[piece[i + 2]]);
				if (isBefore) for (int i = 0; i + 2 < piece.Count; i += 3) gone.Add(new Vector3Int(piece[i], piece[i + 1], piece[i + 2]));
			}
			return gone.Count == 0 ? mesh : Without(mesh, gone);
		}

		// The mesh without some of its triangles
		internal static Mesh Without(Mesh mesh, HashSet<Vector3Int> gone)
		{
			Mesh rest = UnityEngine.Object.Instantiate(mesh);
			rest.name = mesh.name;
			for (int part = 0; part < mesh.subMeshCount; ++part)
			{
				List<int> kept = new List<int>();
				int[] triangles = mesh.GetTriangles(part);
				for (int i = 0; i + 2 < triangles.Length; i += 3)
					if (!gone.Contains(new Vector3Int(triangles[i], triangles[i + 1], triangles[i + 2]))) for (int k = 0; k < 3; ++k) kept.Add(triangles[i + k]);
				rest.SetTriangles(kept, part);
			}
			return rest;
		}
	}
}
