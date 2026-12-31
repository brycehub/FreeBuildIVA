// The Planetary Base central hub has doors between its rooms. They all stand open, except the one between the room with the air and water
// and the laboratory: that one is shut for good, though FreeIva lets you walk right through it. Now it's an open doorway,
// and the two crates that stood right behind the door are gone.
// This goes into the game's own blueprint of the cabin, so the builder and the cabins in flight all have it.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA
{
	static class HubDoor
	{
		const string Cabin = "KKAOSS_Central_Hub_internal";
		static readonly Vector3 low = new Vector3(1.045f, 0.75f, -0.215f), high = new Vector3(1.448f, 0.9f, 0.688f); // the door, in the cabin's space
		static readonly Vector3 lowCrates = new Vector3(0.66f, 0.865f, 0.2f), highCrates = new Vector3(1.3f, 1.49f, 0.78f); // nothing else is in there
		const float Front = 0.8117f, Back = 0.8392f; // the walls on its two sides
		static bool isOpen;

		public static void Open()
		{
			if (isOpen || PartLoader.Instance == null) return;
			InternalModel cabin = PartLoader.GetInternalPart(Cabin);
			if (cabin == null || cabin.internalName != Cabin) return;
			isOpen = true;
			try
			{
				List<Plane> hole = new List<Plane>();
				foreach (int i in new[] { 1, 0, 2 }) // first the way through it
				{
					Vector3 way = Vector3.zero;
					way[i] = 1;
					hole.Add(new Plane(way, high));
					hole.Add(new Plane(-way, low));
				}
				bool isGone = false;
				MeshFilter[] filters = cabin.GetComponentsInChildren<MeshFilter>(true);
				foreach (MeshFilter filter in filters)
				{
					if (filter.name != "Interior1" || filter.sharedMesh == null || !filter.sharedMesh.isReadable) continue;
					Mesh without = WithoutDoor(filter.sharedMesh, Domes.Within(filter.transform, cabin.transform));
					if (without == null) continue;
					filter.sharedMesh = without;
					isGone = true;
				}
				if (!isGone) { OpenDoorways.Log("the hub's shut door isn't where it should be, leaving it"); return; }
				foreach (MeshFilter filter in filters)
				{
					if (filter.name != "Interior2" && filter.name != "Interior3" || filter.sharedMesh == null || !filter.sharedMesh.isReadable) continue;
					Matrix4x4 toCabin = Domes.Within(filter.transform, cabin.transform);
					Mesh cut = Domes.Cut(filter.sharedMesh, toCabin, new List<List<Plane>> { hole }, false, true);
					if (filter.name == "Interior2") Line(cut, toCabin.inverse);
					filter.sharedMesh = cut;
				}
			}
			catch (Exception error) { Debug.LogError("[FreeBuildIVA] couldn't open the hub's door: " + error); }
		}

		static Mesh WithoutDoor(Mesh mesh, Matrix4x4 toCabin)
		{
			Vector3[] at = mesh.vertices;
			for (int i = 0; i < at.Length; ++i) at[i] = toCabin.MultiplyPoint3x4(at[i]);
			HashSet<Vector3Int> door = new HashSet<Vector3Int>();
			Bounds around = new Bounds(), crates = new Bounds();
			around.SetMinMax(low - Vector3.one * 0.04f, high + Vector3.one * 0.04f);
			crates.SetMinMax(lowCrates, highCrates);
			foreach (List<int> piece in Domes.Loose(at, Builder.Pieces.AllTriangles(mesh)))
			{
				bool isDoor = true, isCrate = true;
				foreach (int corner in piece)
				{
					isDoor &= around.Contains(at[corner]);
					isCrate &= crates.Contains(at[corner]);
				}
				if (isDoor || isCrate) for (int i = 0; i + 2 < piece.Count; i += 3) door.Add(new Vector3Int(piece[i], piece[i + 1], piece[i + 2]));
			}
			return door.Count == 0 ? null : Domes.Without(mesh, door);
		}

		// The two walls are a finger's width of nothing apart. This closes the edge of the doorway, in the colour of the wall around it.
		static void Line(Mesh mesh, Matrix4x4 toMesh)
		{
			Vector3[] front = { new Vector3(low.x, Front, low.z), new Vector3(high.x, Front, low.z), new Vector3(high.x, Front, high.z), new Vector3(low.x, Front, high.z) };
			List<Vector3> points = new List<Vector3>(mesh.vertices), normals = new List<Vector3>(mesh.normals);
			List<Vector4> tangents = new List<Vector4>(mesh.tangents);
			List<Vector2> looks = new List<Vector2>(mesh.uv), lights = new List<Vector2>(mesh.uv2);
			int old = points.Count;
			List<int> triangles = new List<int>(mesh.GetTriangles(0));
			Vector3 middle = (low + high) / 2;
			for (int i = 0; i < 4; ++i)
			{
				Vector3 a = front[i], b = front[(i + 1) % 4], c = b + Vector3.up * (Back - Front), d = a + Vector3.up * (Back - Front);
				Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
				bool isRight = Vector3.Dot(normal, middle - a) > 0;
				if (!isRight) normal = -normal;
				int first = points.Count;
				foreach (Vector3 corner in new[] { a, b, c, d })
				{
					int like = Nearest(points, old, toMesh.MultiplyPoint3x4(new Vector3(corner.x, Back, corner.z)));
					// its back edge is the wall's own edge, so it's part of the wall and no loose thing in the builder
					Vector3 own = toMesh.MultiplyPoint3x4(corner);
					bool isEdge = corner.y > (Front + Back) / 2 && (points[like] - own).magnitude < 0.01f;
					points.Add(isEdge ? points[like] : own);
					if (normals.Count >= old) normals.Add(toMesh.MultiplyVector(normal).normalized);
					if (tangents.Count >= old) tangents.Add(tangents[like]);
					if (looks.Count >= old) looks.Add(looks[like]);
					if (lights.Count >= old) lights.Add(lights[like]);
				}
				foreach (int k in isRight ? new[] { 0, 1, 2, 0, 2, 3 } : new[] { 0, 2, 1, 0, 3, 2 }) triangles.Add(first + k);
			}
			if (points.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
			mesh.SetVertices(points);
			if (normals.Count == points.Count) mesh.SetNormals(normals);
			if (tangents.Count == points.Count) mesh.SetTangents(tangents);
			if (looks.Count == points.Count) mesh.SetUVs(0, looks);
			if (lights.Count == points.Count) mesh.SetUVs(1, lights);
			mesh.SetTriangles(triangles, 0);
			mesh.RecalculateBounds();
		}

		static int Nearest(List<Vector3> points, int count, Vector3 to)
		{
			int best = 0;
			for (int i = 1; i < count; ++i) if ((points[i] - to).sqrMagnitude < (points[best] - to).sqrMagnitude) best = i;
			return best;
		}
	}
}
