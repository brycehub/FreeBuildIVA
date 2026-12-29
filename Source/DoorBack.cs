// Some doors only have a front: MMSEV and Planetary Base doors are a panel with nothing behind it, because the room next door always
// had a door of its own there. With one door for both rooms, or a tunnel on the other side, you'd look right through them from there.
// So they get a back. Doors that are the same left and right get a second one that faces the other way, with its writing and handles.
// For others that would put the window in the wrong place, so there it's the same panel seen from behind.

using System.Collections.Generic;
using FreeIva;
using UnityEngine;

namespace FreeBuildIVA
{
	static class DoorBack
	{
		class Marker : MonoBehaviour { }

		const float OneSided = 0.12f; // everything that has a front and a back cancels out to nothing
		static readonly List<string> symmetrical = new List<string> { "htProps_HatchDoor" };
		static readonly Dictionary<Mesh, Mesh> backs = new Dictionary<Mesh, Mesh>(); // null for what has a back already

		public static void Give(FreeIvaHatch hatch)
		{
			Transform door = Doorway.DoorOf(hatch);
			if (door == null || door == hatch.transform || door.GetComponent<Marker>() != null) return;
			door.gameObject.AddComponent<Marker>();
			MeshFilter[] all = door.GetComponentsInChildren<MeshFilter>(true);
			if (symmetrical.Contains(hatch.internalProp.propName)) Second(door.GetComponent<MeshFilter>(), all); // the rest closes the crack next to its hinges
			foreach (MeshFilter filter in all)
			{
				if (!IsSolid(filter)) continue;
				Mesh back = BackOf(filter.sharedMesh);
				if (back == null) continue;
				Copy(filter, back, filter.transform);
			}
		}

		static bool IsSolid(MeshFilter filter) // not the glass
		{
			MeshRenderer renderer = filter.GetComponent<MeshRenderer>();
			return renderer != null && filter.sharedMesh != null && renderer.sharedMaterial != null && renderer.sharedMaterial.renderQueue <= 2500;
		}

		static Transform Copy(MeshFilter filter, Mesh mesh, Transform parent)
		{
			MeshRenderer renderer = filter.GetComponent<MeshRenderer>();
			GameObject other = new GameObject("FreeBuildIVA door back") { layer = filter.gameObject.layer };
			other.transform.SetParent(parent, false);
			other.AddComponent<MeshFilter>().sharedMesh = mesh;
			MeshRenderer look = other.AddComponent<MeshRenderer>();
			look.sharedMaterials = renderer.sharedMaterials;
			look.shadowCastingMode = renderer.shadowCastingMode;
			look.receiveShadows = renderer.receiveShadows;
			look.enabled = renderer.enabled;
			return other.transform;
		}

		// A whole second door, back to back with this one
		static void Second(MeshFilter panel, MeshFilter[] all)
		{
			Vector3 front;
			if (panel == null || !IsSolid(panel) || !HasOnlyFront(panel.sharedMesh, out front)) return;
			Bounds box = panel.sharedMesh.bounds;
			int thin = 0;
			for (int i = 1; i < 3; ++i) if (Mathf.Abs(front[i]) > Mathf.Abs(front[thin])) thin = i;
			int a = (thin + 1) % 3, b = (thin + 2) % 3, tall = box.size[a] > box.size[b] ? a : b;
			Vector3 middle = box.center, up = Vector3.zero;
			middle[thin] = front[thin] > 0 ? box.min[thin] : box.max[thin];
			up[tall] = 1;
			Transform second = new GameObject("FreeBuildIVA second door").transform;
			second.SetParent(panel.transform, false);
			second.localRotation = Quaternion.AngleAxis(180, up);
			Vector3 away = Vector3.zero;
			away[thin] = front[thin] > 0 ? -0.002f : 0.002f;
			second.localPosition = middle - second.localRotation * middle + away;
			Vector3 size = panel.transform.lossyScale;
			foreach (MeshFilter filter in all)
			{
				if (!IsSolid(filter)) continue;
				Transform copy = Copy(filter, filter.sharedMesh, second);
				copy.localPosition = panel.transform.InverseTransformPoint(filter.transform.position);
				copy.localRotation = Quaternion.Inverse(panel.transform.rotation) * filter.transform.rotation;
				Vector3 own = filter.transform.lossyScale;
				copy.localScale = new Vector3(own.x / size.x, own.y / size.y, own.z / size.z);
			}
		}

		static bool HasOnlyFront(Mesh mesh, out Vector3 front)
		{
			front = Vector3.zero;
			if (!mesh.isReadable) return false;
			Vector3[] points = mesh.vertices;
			int[] triangles = mesh.triangles;
			float all = 0;
			for (int i = 0; i + 2 < triangles.Length; i += 3)
			{
				Vector3 area = Vector3.Cross(points[triangles[i + 1]] - points[triangles[i]], points[triangles[i + 2]] - points[triangles[i]]);
				front += area;
				all += area.magnitude;
			}
			return all > 0 && front.magnitude > all * OneSided;
		}

		static Mesh BackOf(Mesh mesh)
		{
			Mesh back;
			if (backs.TryGetValue(mesh, out back)) return back;
			backs.Add(mesh, null);
			Vector3 front;
			if (!HasOnlyFront(mesh, out front)) return null;
			Vector3[] normals = mesh.normals;
			back = Object.Instantiate(mesh);
			back.name = mesh.name + " back";
			for (int i = 0; i < normals.Length; ++i) normals[i] = -normals[i];
			back.normals = normals;
			for (int part = 0; part < mesh.subMeshCount; ++part)
			{
				int[] turned = mesh.GetTriangles(part);
				for (int i = 0; i + 2 < turned.Length; i += 3) { int first = turned[i]; turned[i] = turned[i + 1]; turned[i + 1] = first; }
				back.SetTriangles(turned, part);
			}
			backs[mesh] = back;
			return back;
		}
	}
}
