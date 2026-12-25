using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// A freezer is a crewed part, so the game gives it a cabin of its own. That stands in the same spot as the object the player
	// sees, and brings along a mask that cuts holes into everything around it. So it's only drawn for whoever is in there:
	// their portrait, and the view through their eyes. Everybody else sees the object.
	public class OwnCabin : MonoBehaviour
	{
		static readonly List<OwnCabin> all = new List<OwnCabin>();

		Part part;
		InternalModel model;
		Transform body; // the object in the cabin
		bool isFromInside;
		float next;
		readonly List<Renderer> found = new List<Renderer>();
		readonly HashSet<Renderer> insides = new HashSet<Renderer>(), masks = new HashSet<Renderer>(), looks = new HashSet<Renderer>();

		public static void Watch(Part part, InternalModel model)
		{
			if (!ModuleCabinDevice.IsHidden(part) || model.GetComponent<OwnCabin>() != null) return;
			OwnCabin own = model.gameObject.AddComponent<OwnCabin>();
			own.part = part;
			own.model = model;
			own.Gather();
		}

		void OnEnable()
		{
			if (all.Count == 0) Camera.onPreCull += Choose;
			all.Add(this);
		}

		void OnDisable()
		{
			all.Remove(this);
			if (all.Count == 0) Camera.onPreCull -= Choose;
			foreach (Renderer look in looks) Switch(look, true);
		}

		// Kerbals come and go. Those who left have to be seen again.
		void Gather()
		{
			next = Time.unscaledTime + 0.25f;
			foreach (Renderer inside in insides) if (inside != null && !inside.transform.IsChildOf(model.transform)) inside.forceRenderingOff = false;
			insides.Clear();
			masks.Clear();
			model.GetComponentsInChildren(true, found);
			foreach (Renderer renderer in found) (Room.IsMask(renderer) ? masks : insides).Add(renderer);
			foreach (Renderer mask in masks) Switch(mask, false);

			if (body == null)
			{
				body = BodyOf(part);
				looks.Clear();
				if (body != null) looks.UnionWith(body.GetComponentsInChildren<Renderer>(true));
			}
			Show();
		}

		static Transform BodyOf(Part part)
		{
			ModuleCabinDevice module = ModuleCabinDevice.On(part);
			Room room = module == null || part.parent == null || part.parent.internalModel == null ? null : Room.Of(part.parent.internalModel);
			if (room == null) return null;
			foreach (Item item in room.Items) if (item.Device != null && item.Device.Id == module.inside) return item.Body;
			return null;
		}

		static void Switch(Renderer renderer, bool isOn) { if (renderer != null && renderer.forceRenderingOff == isOn) renderer.forceRenderingOff = !isOn; }

		void Show()
		{
			foreach (Renderer inside in insides) Switch(inside, isFromInside);
			foreach (Renderer look in looks) Switch(look, !isFromInside);
		}

		void LateUpdate() { if (Time.unscaledTime >= next || body == null && looks.Count > 0) Gather(); }

		// Right before a camera takes its picture
		static void Choose(Camera camera)
		{
			Transform eye = camera.transform;
			foreach (OwnCabin own in all)
			{
				bool isInside = eye.IsChildOf(own.model.transform);
				if (isInside == own.isFromInside) continue;
				own.isFromInside = isInside;
				own.Show();
			}
		}
	}
}
