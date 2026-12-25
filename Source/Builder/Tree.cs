using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Unity's own searches skip everything that's switched off. When a saved ship is loaded, a whole cabin still is while
	// we build in it, so these only look at what's switched off inside the cabin.
	public static class Tree
	{
		public static List<T> Under<T>(Transform top) where T : Component
		{
			List<T> found = new List<T>();
			foreach (T one in top.GetComponentsInChildren<T>(true)) if (IsOn(one.transform, top)) found.Add(one);
			return found;
		}

		public static bool IsOn(Transform one, Transform top)
		{
			for (Transform t = one; t != null && t != top; t = t.parent) if (!t.gameObject.activeSelf) return false;
			return true;
		}

		public static T Above<T>(Transform from) where T : Component
		{
			for (Transform t = from; t != null; t = t.parent)
			{
				T found = t.GetComponent<T>();
				if (found != null) return found;
			}
			return null;
		}
	}
}
