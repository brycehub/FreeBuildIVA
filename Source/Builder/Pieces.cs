using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Some cabins are one big model with the furniture welded in. This finds the loose bits (a chair, a bag, a box)
	// so each can be taken out on its own.
	public class Cluster
	{
		public Bounds Bounds; // in the cabin's space
		public Bounds OwnBounds; // in the mesh's own space
		public Vector3 Outside; // where its surface points on average, in the cabin's space: near zero for a closed shape
		public Vector3 Center; // of its surface, in the cabin's space: this is how a saved layout finds it again
		public List<int> Triangles = new List<int>(); // first index of each triangle, counted across all submeshes
		public Ladders.Shape Ladder; // if it's one, or something else to hold on to
	}

	public static class Pieces
	{
		public const float LargestPiece = 1.9f, LargestGroup = 1.35f, SmallestPiece = 0.04f;

		class Island
		{
			public Vector3 Low = Vector3.one * float.MaxValue, High = Vector3.one * float.MinValue;
			public List<int> Triangles = new List<int>();
			public Island Into;
			public bool IsSeat;
			public Vector3 Size { get { return High - Low; } }
			public float Longest { get { Vector3 s = Size; return Mathf.Max(s.x, Mathf.Max(s.y, s.z)); } }
			public bool IsSheet { get { Vector3 s = Size; float thin = Mathf.Min(s.x, Mathf.Min(s.y, s.z)); return thin < 0.012f && Longest > 0.3f; } }
			public Island Top { get { Island i = this; while (i.Into != null) i = i.Into; return i; } }
		}

		public static List<Cluster> Find(Mesh mesh, Matrix4x4 toRoom, float roomSize, List<Matrix4x4> seats)
		{
			return Find(mesh.vertices, AllTriangles(mesh), toRoom, roomSize, seats);
		}

		// Plain numbers only, so this can run in the background
		public static List<Cluster> Find(Vector3[] own, int[] triangles, Matrix4x4 toRoom, float roomSize, List<Matrix4x4> seats)
		{
			Vector3[] points = new Vector3[own.Length];
			for (int i = 0; i < own.Length; ++i) points[i] = toRoom.MultiplyPoint3x4(own[i]);

			// points in the same spot belong together
			Dictionary<Vector3Int, int> spots = new Dictionary<Vector3Int, int>(own.Length);
			int[] spot = new int[own.Length];
			for (int i = 0; i < own.Length; ++i)
			{
				Vector3Int key = new Vector3Int(Mathf.RoundToInt(points[i].x * 2000), Mathf.RoundToInt(points[i].y * 2000), Mathf.RoundToInt(points[i].z * 2000));
				int number;
				if (!spots.TryGetValue(key, out number)) spots.Add(key, number = spots.Count);
				spot[i] = number;
			}
			int[] parent = new int[spots.Count];
			for (int i = 0; i < parent.Length; ++i) parent[i] = i;
			for (int i = 0; i + 2 < triangles.Length; i += 3)
			{
				int a = Root(parent, spot[triangles[i]]), b = Root(parent, spot[triangles[i + 1]]);
				parent[b] = a;
				parent[Root(parent, spot[triangles[i + 2]])] = a;
			}

			Dictionary<int, Island> byRoot = new Dictionary<int, Island>();
			List<Island> islands = new List<Island>();
			for (int i = 0; i + 2 < triangles.Length; i += 3)
			{
				int root = Root(parent, spot[triangles[i]]);
				Island island;
				if (!byRoot.TryGetValue(root, out island)) { byRoot.Add(root, island = new Island()); islands.Add(island); }
				island.Triangles.Add(i);
				for (int k = 0; k < 3; ++k)
				{
					Vector3 p = points[triangles[i + k]];
					island.Low = Vector3.Min(island.Low, p);
					island.High = Vector3.Max(island.High, p);
				}
			}

			// the hull and anything as big as the cabin stays put
			float limit = Mathf.Min(LargestPiece, roomSize * 0.75f);
			islands.RemoveAll(island => island.Longest > limit);
			islands.Sort((a, b) => Volume(b).CompareTo(Volume(a)));

			// everything around a seat is part of that seat
			foreach (Matrix4x4 seat in seats)
			{
				Matrix4x4 toSeat = seat.inverse;
				Island first = null;
				foreach (Island island in islands)
				{
					if (island.Into != null || island.IsSheet || island.Longest > LargestGroup) continue;
					Vector3 at = toSeat.MultiplyPoint3x4((island.Low + island.High) * 0.5f);
					if (Mathf.Abs(at.x) > 0.24f || at.y < -0.5f || at.y > 0.75f || Mathf.Abs(at.z) > 0.3f) continue;
					if (first == null) first = island; else TryJoin(first, island, 1.6f);
				}
				if (first != null) first.Top.IsSeat = true;
			}

			// small bits join the thing they sit in or on
			for (int i = 1; i < islands.Count; ++i)
			{
				Island small = islands[i];
				if (small.Into != null || small.IsSheet) continue;
				Island best = null;
				float bestShare = 0;
				for (int j = 0; j < i; ++j)
				{
					Island big = islands[j].Top;
					if (big == small || islands[j].IsSheet) continue;
					float share = Overlap(big, small);
					if (small.IsSeat || share < (big.IsSeat ? 0.6f : 0.12f)) continue; // next to it isn't part of it
					if (share > bestShare) { bestShare = share; best = big; }
				}
				if (best != null) TryJoin(best, small, LargestGroup);
			}

			List<Cluster> clusters = new List<Cluster>();
			foreach (Island island in islands)
			{
				if (island.Into != null || island.Longest < SmallestPiece) continue;
				Vector3 sum = Vector3.zero;
				Bounds ownBounds = new Bounds(own[triangles[island.Triangles[0]]], Vector3.zero);
				foreach (int t in island.Triangles) for (int k = 0; k < 3; ++k) ownBounds.Encapsulate(own[triangles[t + k]]);
				Vector3 facing = Vector3.zero;
				float area = 0;
				foreach (int t in island.Triangles)
				{
					Vector3 cross = Vector3.Cross(points[triangles[t + 1]] - points[triangles[t]], points[triangles[t + 2]] - points[triangles[t]]);
					facing += cross;
					area += cross.magnitude;
				}
				if (toRoom.determinant < 0) facing = -facing;
				foreach (int t in island.Triangles) sum += (points[triangles[t]] + points[triangles[t + 1]] + points[triangles[t + 2]]) / 3;
				Bounds bounds = new Bounds();
				bounds.SetMinMax(island.Low, island.High);
				List<int> corners = new List<int>();
				if (island.Longest > 0.2f && island.Triangles.Count < 6000) foreach (int t in island.Triangles) for (int k = 0; k < 3; ++k) corners.Add(triangles[t + k]);
				clusters.Add(new Cluster { Ladder = corners.Count == 0 ? null : Ladders.Find(points, corners), Bounds = bounds, OwnBounds = ownBounds, Outside = area > 0 ? facing / area : Vector3.zero, Center = sum / island.Triangles.Count, Triangles = island.Triangles });
			}
			return clusters;
		}

		static int Root(int[] parent, int i)
		{
			while (parent[i] != i) i = parent[i] = parent[parent[i]];
			return i;
		}

		static float Volume(Island island)
		{
			Vector3 size = island.Size + Vector3.one * 0.01f;
			return size.x * size.y * size.z;
		}

		// How much of the small one's box lies inside the big one's
		static float Overlap(Island big, Island small)
		{
			const float near = 0.008f;
			Vector3 low = Vector3.Max(big.Low - Vector3.one * near, small.Low - Vector3.one * near), high = Vector3.Min(big.High + Vector3.one * near, small.High + Vector3.one * near);
			Vector3 size = high - low;
			if (size.x <= 0 || size.y <= 0 || size.z <= 0) return 0;
			Vector3 whole = small.Size + Vector3.one * 2 * near;
			return size.x * size.y * size.z / (whole.x * whole.y * whole.z);
		}

		static void TryJoin(Island big, Island small, float limit)
		{
			big = big.Top;
			if (big == small) return;
			Vector3 low = Vector3.Min(big.Low, small.Low), high = Vector3.Max(big.High, small.High), size = high - low;
			if (Mathf.Max(size.x, Mathf.Max(size.y, size.z)) > limit) return;
			small.Into = big;
			big.Low = low;
			big.High = high;
			big.Triangles.AddRange(small.Triangles);
		}

		public static int[] AllTriangles(Mesh mesh)
		{
			if (mesh.subMeshCount == 1) return mesh.triangles;
			List<int> all = new List<int>();
			for (int i = 0; i < mesh.subMeshCount; ++i) all.AddRange(mesh.GetTriangles(i));
			return all.ToArray();
		}
	}

	// Reads a mesh once and cuts any number of smaller ones out of it
	public class MeshCopier
	{
		readonly string name;
		readonly Vector3[] vertices, normals;
		readonly Vector4[] tangents;
		readonly Vector2[] uv, uv2;
		readonly Color32[] colors;
		readonly int[][] triangles;
		readonly int[] renumber;

		public MeshCopier(Mesh mesh)
		{
			name = mesh.name;
			vertices = mesh.vertices;
			normals = mesh.normals;
			tangents = mesh.tangents;
			uv = mesh.uv;
			uv2 = mesh.uv2;
			colors = mesh.colors32;
			triangles = new int[mesh.subMeshCount][];
			for (int i = 0; i < triangles.Length; ++i) triangles[i] = mesh.GetTriangles(i);
			renumber = new int[vertices.Length];
			for (int i = 0; i < renumber.Length; ++i) renumber[i] = -1;
		}

		// A mesh with only these triangles
		public Mesh Take(IEnumerable<int> chosen)
		{
			List<int>[] result = new List<int>[triangles.Length];
			for (int s = 0; s < result.Length; ++s) result[s] = new List<int>();
			List<int> kept = new List<int>();
			foreach (int t in chosen)
			{
				int s = 0, first = t;
				while (first >= triangles[s].Length) first -= triangles[s++].Length;
				Add(triangles[s], first, result[s], kept);
			}
			return Finish(result, kept);
		}

		// A mesh without these triangles
		public Mesh Leave(HashSet<int> chosen)
		{
			List<int>[] result = new List<int>[triangles.Length];
			List<int> kept = new List<int>();
			int offset = 0;
			for (int s = 0; s < result.Length; ++s)
			{
				result[s] = new List<int>(triangles[s].Length);
				for (int i = 0; i + 2 < triangles[s].Length; i += 3) if (!chosen.Contains(offset + i)) Add(triangles[s], i, result[s], kept);
				offset += triangles[s].Length;
			}
			return Finish(result, kept);
		}

		void Add(int[] from, int first, List<int> to, List<int> kept)
		{
			for (int k = 0; k < 3; ++k)
			{
				int v = from[first + k];
				if (renumber[v] < 0) { renumber[v] = kept.Count; kept.Add(v); }
				to.Add(renumber[v]);
			}
		}

		Mesh Finish(List<int>[] result, List<int> kept)
		{
			foreach (int v in kept) renumber[v] = -1;
			Mesh mesh = new Mesh { name = name };
			if (kept.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
			mesh.vertices = Pick(vertices, kept);
			if (normals.Length == vertices.Length) mesh.normals = Pick(normals, kept);
			if (tangents.Length == vertices.Length) mesh.tangents = Pick(tangents, kept);
			if (uv.Length == vertices.Length) mesh.uv = Pick(uv, kept);
			if (uv2.Length == vertices.Length) mesh.uv2 = Pick(uv2, kept);
			if (colors.Length == vertices.Length) mesh.colors32 = Pick(colors, kept);
			mesh.subMeshCount = result.Length;
			for (int s = 0; s < result.Length; ++s) mesh.SetTriangles(result[s], s);
			mesh.RecalculateBounds();
			return mesh;
		}

		static T[] Pick<T>(T[] from, List<int> which)
		{
			T[] result = new T[which.Count];
			for (int i = 0; i < result.Length; ++i) result[i] = from[which[i]];
			return result;
		}
	}
}
