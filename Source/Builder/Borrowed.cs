using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FreeBuildIVA.Builder
{
	// Some of the best things to put in a cabin are part of another mod's cabin, like a cryopod with a lid that moves. A part in
	// Equipment.cfg can use that whole cabin as its model and say which objects it wants. Once everything is loaded, the rest is
	// taken off here, from the part and from its own cabin, and what's left goes into the middle.
	public static class Borrowed
	{
		public static void Prepare()
		{
			foreach (AvailablePart info in PartLoader.LoadedPartsList)
			{
				ModuleCabinDevice module = ModuleCabinDevice.On(info.partPrefab);
				if (module == null || !module.IsBorrowed) continue;
				try { Take(info, module.pieces.Split(',')); }
				catch (Exception error) { Debug.LogError("[FreeBuildIVA] couldn't make " + info.name + ": " + error); }
			}
		}

		static void Take(AvailablePart info, string[] pieces)
		{
			HashSet<string> all = new HashSet<string>(), first = new HashSet<string> { pieces[0].Trim() };
			foreach (string piece in pieces) all.Add(piece.Trim());
			string wanted = info.internalConfig.GetValue("name");
			InternalModel cabin = PartLoader.Instance.internalParts.Find(model => model != null && model.internalName == wanted);
			Transform looks = info.partPrefab.transform.Find("model");
			Transform inside = cabin == null ? null : cabin.transform.Find("model"); // next to that are its seats, which the game needs
			if (inside == null || looks == null) throw new Exception("its cabin " + wanted + " isn't there");

			foreach (Transform child in ChildrenOf(inside)) Strip(child, all);
			foreach (Transform child in ChildrenOf(looks)) Strip(child, first);
			if (info.iconPrefab != null) foreach (Transform child in ChildrenOf(info.iconPrefab.transform)) Strip(child, first);

			Transform pod = Find(inside, pieces[0].Trim());
			Bounds bounds;
			if (pod == null || !Item.Measure(cabin.transform, new[] { pod }, out bounds)) throw new Exception("there's no " + pieces[0] + " in " + wanted);
			inside.localPosition -= bounds.center;
			// the game turns a cabin like this inside its part, and both have to be in the same spot
			looks.localRotation = Room.InPart;
			looks.localPosition = Room.InPart * -bounds.center;
		}

		static List<Transform> ChildrenOf(Transform parent)
		{
			List<Transform> children = new List<Transform>();
			foreach (Transform child in parent) children.Add(child);
			return children;
		}

		static Transform Find(Transform top, string name)
		{
			foreach (Transform each in top.GetComponentsInChildren<Transform>(true)) if (each.name == name) return each;
			return null;
		}

		// Returns whether anything is left
		static bool Strip(Transform piece, HashSet<string> keep)
		{
			if (keep.Contains(piece.name)) return true;
			bool isNeeded = false;
			foreach (Transform child in ChildrenOf(piece)) isNeeded |= Strip(child, keep);
			if (!isNeeded) { Object.DestroyImmediate(piece.gameObject); return false; }
			// only here to hold what's below it
			foreach (Component part in piece.GetComponents<Component>()) if (part is Renderer || part is MeshFilter || part is Collider || part is Light || part is Camera || part is Animation) Object.DestroyImmediate(part);
			return true;
		}
	}
}
