using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Small ship parts make fine furniture too: tanks, batteries, experiments, lights. Only their looks are used,
	// so nothing in here works, weighs or bumps into anything. (The ones that do work are in DeviceParts.)
	public static class ShipParts
	{
		const int InteriorLayer = 20;
		public const float Smallest = 0.06f, Largest = 1.4f;

		static Transform ModelOf(string name, out AvailablePart info)
		{
			info = PartLoader.getPartInfoByName(name);
			if (info == null || info.partPrefab == null) return null;
			return info.partPrefab.transform.Find("model");
		}

		static bool IsShown(Transform piece, Transform top)
		{
			for (Transform t = piece; t != null && t != top; t = t.parent) if (!t.gameObject.activeSelf) return false;
			return true;
		}

		static bool IsLooks(MeshRenderer renderer, Transform top)
		{
			if (!renderer.enabled || !IsShown(renderer.transform, top) || Room.IsMask(renderer)) return false;
			Material material = renderer.sharedMaterial;
			if (material == null || material.shader == null) return false;
			string shader = material.shader.name; // engine flames and the like
			return shader.IndexOf("Particle", System.StringComparison.OrdinalIgnoreCase) < 0 && shader.IndexOf("Additive", System.StringComparison.OrdinalIgnoreCase) < 0 && shader.IndexOf("Waterfall", System.StringComparison.OrdinalIgnoreCase) < 0;
		}

		public static GameObject Copy(string name)
		{
			AvailablePart info;
			Transform model = ModelOf(name, out info);
			if (model == null) return null;
			GameObject copy = new GameObject(name) { layer = InteriorLayer };
			Matrix4x4 toPart = info.partPrefab.transform.worldToLocalMatrix;
			foreach (MeshRenderer from in model.GetComponentsInChildren<MeshRenderer>(true))
			{
				Mesh mesh = Item.MeshOf(from);
				if (mesh == null || !IsLooks(from, model)) continue;
				GameObject piece = new GameObject(from.name) { layer = InteriorLayer };
				piece.transform.SetParent(copy.transform, false);
				piece.transform.localPosition = toPart.MultiplyPoint3x4(from.transform.position);
				piece.transform.localRotation = Quaternion.Inverse(info.partPrefab.transform.rotation) * from.transform.rotation;
				piece.transform.localScale = from.transform.lossyScale;
				piece.AddComponent<MeshFilter>().sharedMesh = mesh;
				piece.AddComponent<MeshRenderer>().sharedMaterials = from.sharedMaterials;
			}
			Fish.Put(copy, info);
			return copy;
		}

		// A box around the whole part, in the part's own space
		public static bool Measure(AvailablePart info, out Bounds bounds)
		{
			bounds = new Bounds();
			AvailablePart same;
			Transform model = ModelOf(info.name, out same);
			if (model == null || same != info) return false;
			bool any = false;
			Matrix4x4 toPart = info.partPrefab.transform.worldToLocalMatrix;
			foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(true))
			{
				Mesh mesh = Item.MeshOf(renderer);
				if (mesh == null || !IsLooks(renderer, model)) continue;
				Matrix4x4 matrix = toPart * renderer.transform.localToWorldMatrix;
				Bounds own = mesh.bounds;
				for (int i = 0; i < 8; ++i)
				{
					Vector3 corner = matrix.MultiplyPoint3x4(own.center + Vector3.Scale(own.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
					if (any) bounds.Encapsulate(corner); else { bounds = new Bounds(corner, Vector3.zero); any = true; }
				}
			}
			return any;
		}

		public static Entry EntryFor(AvailablePart info)
		{
			if (info == null || info.partPrefab == null || DeviceParts.IsOurs(info) || info.TechHidden || info.category == PartCategories.none || info.name.StartsWith("kerbalEVA", System.StringComparison.Ordinal)) return null;
			Bounds bounds;
			if (!Measure(info, out bounds)) return null;
			float longest = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
			return longest < Smallest || longest > Largest ? null : Describe(info, bounds, "part:", Catalog.ShipParts);
		}

		public static Entry Describe(AvailablePart info, Bounds bounds, string prefix, string category)
		{
			Entry entry = new Entry { Source = prefix + info.name, Name = info.title, Mod = Catalog.ModOf(info), Category = category, Bounds = bounds, IsFixed = true };
			// things that go on the side of a ship stick to walls here too
			AttachNode side = info.partPrefab.srfAttachNode;
			bool hasEnds = info.partPrefab.attachNodes != null && info.partPrefab.attachNodes.Count > 0;
			if (side != null && !hasEnds && side.orientation.sqrMagnitude > 0.01f)
			{
				Vector3 axis = Room.NearestAxis(side.orientation);
				entry.Sticks = true;
				entry.Up = Vector3.Dot(bounds.center - side.position, axis) >= 0 ? axis : -axis;
				entry.Front = Mathf.Abs(entry.Up.y) > 0.5f ? Vector3.forward : Vector3.up;
			}
			return entry;
		}
	}
}
