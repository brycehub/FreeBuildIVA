// The habitation dome has two deck chairs on its roof. They're part of the part, so they couldn't be taken away. Now they're
// furniture of its cabin, like everything else in there: that goes into the game's own blueprint of the cabin, so the builder,
// the parts list and the cabins in flight all know them. The part itself shows its chairs as long as nobody changed them.

using System;
using System.Collections.Generic;
using FreeBuildIVA.Builder;
using UnityEngine;

namespace FreeBuildIVA
{
	static partial class Domes
	{
		const string ChairPart = "sspx-dome-habitation-5-1", ChairCabin = "sspx-dome-habitation-5-1-iva", ChairMesh = "Anachronisms";
		const string ChairName = "DeckChair"; // this is in saved ships
		const string ChairOutside = "FreeBuildIVA deck chair";

		class Chair
		{
			public Mesh Mesh;
			public Vector3 Position; // both as seen from the cabin
			public Quaternion Rotation;
		}

		static readonly List<Chair> chairs = new List<Chair>();
		static Mesh withoutChairs, withChairs;
		static Material chairLook;

		// in the part: a spot on the line down the middle of each chair, and which way that goes
		static readonly Vector2[] chairSpots = { new Vector2(0.05f, 0.88f), new Vector2(0.60f, 0.68f) }, chairWays = { new Vector2(-0.39f, -0.92f), new Vector2(-0.707f, -0.707f) };

		public static void FurnishDeck()
		{
			if (chairs.Count > 0 || PartLoader.Instance == null) return;
			AvailablePart info = PartLoader.getPartInfoByName(ChairPart);
			InternalModel cabin = PartLoader.GetInternalPart(ChairCabin);
			if (info == null || info.partPrefab == null || cabin == null) return;
			MeshFilter from = ChairsOf(info.partPrefab);
			if (from == null || from.sharedMesh == null || !from.sharedMesh.isReadable) return;

			Matrix4x4 toHere = Within(from.transform, info.partPrefab.transform);
			Vector3[] points = from.sharedMesh.vertices;
			for (int i = 0; i < points.Length; ++i) points[i] = toHere.MultiplyPoint3x4(points[i]);
			int[] triangles = Pieces.AllTriangles(from.sharedMesh);
			Dictionary<Vector3Int, int> starts = new Dictionary<Vector3Int, int>();
			for (int i = 0; i + 2 < triangles.Length; i += 3) starts[new Vector3Int(triangles[i], triangles[i + 1], triangles[i + 2])] = i;
			List<int>[] own = { new List<int>(), new List<int>() };
			foreach (List<int> piece in Loose(points, triangles))
			{
				Vector3 low = Vector3.one * float.MaxValue, high = -low;
				foreach (int corner in piece) { low = Vector3.Min(low, points[corner]); high = Vector3.Max(high, points[corner]); }
				if (low.y < 0.7f) continue; // the lids of the vents
				Vector2 at = new Vector2(low.x + high.x, low.z + high.z) / 2;
				float[] beside = new float[2];
				for (int i = 0; i < 2; ++i) beside[i] = Mathf.Abs((at.x - chairSpots[i].x) * chairWays[i].y - (at.y - chairSpots[i].y) * chairWays[i].x);
				List<int> chair = own[beside[0] < beside[1] ? 0 : 1];
				for (int i = 0; i < piece.Count; i += 3) chair.Add(starts[new Vector3Int(piece[i], piece[i + 1], piece[i + 2])]);
			}
			if (own[0].Count == 0 || own[1].Count == 0) return;

			MeshCopier copier = new MeshCopier(from.sharedMesh);
			HashSet<int> all = new HashSet<int>(own[0]);
			all.UnionWith(own[1]);
			withChairs = from.sharedMesh;
			withoutChairs = copier.Leave(all);
			withoutChairs.name = withChairs.name;
			MeshRenderer like = from.GetComponent<MeshRenderer>();
			chairLook = new Material(like.sharedMaterial) { name = "FreeBuildIVA deck chair" };
			if (chairLook.HasProperty("_EmissiveColor")) chairLook.SetColor("_EmissiveColor", Color.black);
			Transform room = cabin.transform.Find("model") ?? cabin.transform;
			for (int i = 0; i < 2; ++i)
			{
				// its own middle at the bottom, and its length along Z
				Mesh mesh = copier.Take(own[i]);
				Quaternion turn = Quaternion.LookRotation(new Vector3(chairWays[i].x, 0, chairWays[i].y), Vector3.up);
				Matrix4x4 toChair = Matrix4x4.Rotate(Quaternion.Inverse(turn)) * toHere;
				Vector3[] now = mesh.vertices, normals = mesh.normals;
				Vector4[] tangents = mesh.tangents;
				Vector3 low = Vector3.one * float.MaxValue, high = -low;
				for (int k = 0; k < now.Length; ++k) { now[k] = toChair.MultiplyPoint3x4(now[k]); low = Vector3.Min(low, now[k]); high = Vector3.Max(high, now[k]); }
				Vector3 foot = new Vector3((low.x + high.x) / 2, low.y, (low.z + high.z) / 2);
				for (int k = 0; k < now.Length; ++k) now[k] -= foot;
				for (int k = 0; k < normals.Length; ++k) normals[k] = toChair.MultiplyVector(normals[k]).normalized;
				for (int k = 0; k < tangents.Length; ++k) { Vector3 along = toChair.MultiplyVector(tangents[k]).normalized; tangents[k] = new Vector4(along.x, along.y, along.z, tangents[k].w); }
				mesh.vertices = now;
				mesh.normals = normals;
				mesh.tangents = tangents;
				mesh.RecalculateBounds();
				mesh.name = ChairName;
				Quaternion back = Quaternion.Inverse(toPart);
				Chair chair = new Chair { Mesh = mesh, Position = back * (turn * foot), Rotation = back * turn };
				chairs.Add(chair);

				GameObject body = new GameObject(ChairName) { layer = 16 };
				Matrix4x4 inverse = Within(room, cabin.transform).inverse;
				body.transform.SetParent(room, false);
				body.transform.localPosition = inverse.MultiplyPoint3x4(chair.Position);
				body.transform.localRotation = inverse.rotation * chair.Rotation;
				body.AddComponent<MeshFilter>().sharedMesh = mesh;
				body.AddComponent<MeshRenderer>().sharedMaterial = chairLook;
			}
		}

		static MeshFilter ChairsOf(Part part)
		{
			if (part == null || part.partInfo == null && part.name != ChairPart) return null;
			foreach (MeshFilter filter in part.FindModelComponents<MeshFilter>()) if (filter.name == ChairMesh) return filter;
			return null;
		}

		// From outside of the ship you see the part. When its chairs were moved or taken away, it has to show that.
		public static void ShowChairs(Part part)
		{
			if (chairs.Count == 0 || part == null || part.partInfo == null || part.partInfo.name != ChairPart || open.ContainsKey(part)) return; // while someone's inside, you see those of the cabin
			MeshFilter filter = ChairsOf(part);
			ModuleInteriorLayout module = ModuleInteriorLayout.On(part);
			if (filter == null || module == null) return;
			foreach (Transform old in part.FindModelTransforms(ChairOutside)) UnityEngine.Object.DestroyImmediate(old.gameObject);
			Change[] changes = new Change[chairs.Count];
			bool isChanged = false;
			Layout layout = module.Find(ChairCabin);
			if (layout != null) foreach (Change change in layout.Changes)
				for (int i = 0; i < changes.Length; ++i)
					if (change.Kind != ChangeKind.Added && change.Item == "mesh:" + ChairCabin + "|" + ChairName + "|" + i) { changes[i] = change; isChanged = true; }
			filter.sharedMesh = isChanged ? withoutChairs : withChairs;
			if (!isChanged) return;
			MeshRenderer like = filter.GetComponent<MeshRenderer>();
			for (int i = 0; i < changes.Length; ++i)
			{
				if (changes[i] != null && changes[i].Kind == ChangeKind.Removed) continue;
				Vector3 position = toPart * chairs[i].Position;
				Quaternion rotation = toPart * chairs[i].Rotation;
				if (changes[i] != null) module.Spot(changes[i], out position, out rotation);
				GameObject body = new GameObject(ChairOutside) { layer = filter.gameObject.layer };
				Transform parent = part.transform.Find("model") ?? part.transform;
				Matrix4x4 inverse = Within(parent, part.transform).inverse;
				body.transform.SetParent(parent, false);
				body.transform.localPosition = inverse.MultiplyPoint3x4(position);
				body.transform.localRotation = inverse.rotation * rotation;
				body.transform.localScale = Vector3.one * (changes[i] == null ? 1 : changes[i].Scale);
				body.AddComponent<MeshFilter>().sharedMesh = chairs[i].Mesh;
				body.AddComponent<MeshRenderer>().sharedMaterials = like.sharedMaterials;
			}
		}
	}
}
