// Under a dome the floor, the walls of the building and the glass belong to the part, not to its cabin. The builder only knew what's in
// the cabin, so there was nothing out there to put things on.

using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA
{
	static partial class Domes
	{
		public const string GroundName = "InteriorBuilder ground";

		// Everything of the part you can point at from inside, one after the other: there's a lot of it. They go with the cabin.
		public static IEnumerable<GameObject> Ground(InternalModel model, Part part)
		{
			if (!IsDome(model) || part == null) yield break;
			Transform body = part.transform.Find("model") ?? part.transform;
			foreach (MeshRenderer renderer in body.GetComponentsInChildren<MeshRenderer>(false))
			{
				if (renderer == null || model == null) continue;
				MeshFilter filter = renderer.GetComponent<MeshFilter>();
				if (!renderer.enabled || filter == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable || renderer.name == ChairOutside || IsPlant(filter) || renderer.GetComponentInParent<Part>() != part) continue;
				Mesh mesh = WithDoors(model, filter, part);
				if (mesh == null || mesh.vertexCount < 3 || !mesh.isReadable) continue;
				GameObject ground = new GameObject(GroundName);
				ground.transform.SetParent(model.transform, false);
				Matrix4x4 place = Matrix4x4.Rotate(Quaternion.Inverse(toPart)) * Within(filter.transform, part.transform);
				ground.transform.localPosition = place.GetColumn(3);
				ground.transform.localRotation = place.rotation;
				ground.transform.localScale = place.lossyScale;
				ground.AddComponent<MeshCollider>().sharedMesh = mesh;
				yield return ground;
			}
		}

		// The space a kerbal can walk around in, in the cabin's own space
		public static Bounds? Space(InternalModel model)
		{
			Bounds? all = null;
			foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
			{
				if (filter.name != "depthMask" || filter.sharedMesh == null) continue;
				Bounds here = Builder.WallPatch.Transformed(filter.sharedMesh.bounds, Within(filter.transform, model.transform));
				if (all.HasValue) here.Encapsulate(all.Value);
				all = here;
			}
			return all;
		}
	}
}
