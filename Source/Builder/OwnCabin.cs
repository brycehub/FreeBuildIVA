using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// A freezer is a crewed part, so the game gives it a cabin of its own. That stands in the same spot as the object the player
	// sees, and brings along a mask that cuts holes into everything around it. The mask is never drawn. The cabin is, for whoever
	// is in there (their portrait, and the view through their eyes), and for everybody else through the freezer's window: that's
	// clear while it's empty or somebody awake sits in there, and frosted once they're frozen.
	// A borrowed pod moves: there its cabin is the pod itself, and the still object isn't drawn at all.
	public class OwnCabin : MonoBehaviour
	{
		static readonly List<OwnCabin> all = new List<OwnCabin>();

		Part part;
		InternalModel model;
		Transform body; // the object in the cabin
		bool isFromInside, isClear, isWhole, isInRing;
		float next;
		readonly List<Renderer> found = new List<Renderer>();
		readonly HashSet<Renderer> insides = new HashSet<Renderer>(), masks = new HashSet<Renderer>(), looks = new HashSet<Renderer>(), windows = new HashSet<Renderer>();

		public static void Watch(Part part, InternalModel model)
		{
			if (!ModuleCabinDevice.IsHidden(part) || model.GetComponent<OwnCabin>() != null) return;
			OwnCabin own = model.gameObject.AddComponent<OwnCabin>();
			own.part = part;
			own.model = model;
			own.isWhole = ModuleCabinDevice.On(part).IsBorrowed;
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
			foreach (Renderer renderer in found)
			{
				if (renderer.GetComponentInParent<Camera>() != null) continue; // mods like Deferred hang things of their own on cameras, and one can be in here
				(Room.IsMask(renderer) ? masks : insides).Add(renderer);
			}
			foreach (Renderer mask in masks) Switch(mask, false);

			if (body == null)
			{
				body = BodyOf(part);
				Room room = body == null ? null : Ring.RoomWith(part);
				isInRing = room != null && room.IsRing;
				looks.Clear();
				windows.Clear();
				if (body != null) looks.UnionWith(body.GetComponentsInChildren<Renderer>(true));
				if (Freezers.On(part) != null) foreach (Renderer look in looks) if (look.name.EndsWith("-Window", System.StringComparison.Ordinal)) windows.Add(look);
			}
			isClear = windows.Count > 0 && ModuleCabinDevice.Frozen(part) == 0;
			Show();
		}

		static Transform BodyOf(Part part)
		{
			ModuleCabinDevice module = ModuleCabinDevice.On(part);
			Room room = module == null ? null : Ring.RoomWith(part);
			if (room == null) return null;
			foreach (Item item in room.Items) if (item.Device != null && item.Device.Id == module.inside) return item.Body;
			return null;
		}

		static void Switch(Renderer renderer, bool isOn) { if (renderer != null && renderer.forceRenderingOff == isOn) renderer.forceRenderingOff = !isOn; }

		void Show()
		{
			foreach (Renderer inside in insides) Switch(inside, isFromInside || isClear || isWhole);
			foreach (Renderer look in looks) Switch(look, !isFromInside && !isWhole && !(isClear && windows.Contains(look)));
		}

		void LateUpdate()
		{
			if (Time.unscaledTime >= next || body == null && looks.Count > 0) Gather();
			if (isInRing && body != null) model.transform.SetPositionAndRotation(body.position, body.rotation * Room.InPart); // the ring spins, and this one has to go along
		}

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
