using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace FreeBuildIVA.Builder
{
	// Inside, a short right click on something that works opens its menu, like it does on parts outside.
	// Holding the button still looks around.
	[KSPAddon(KSPAddon.Startup.Flight, false)]
	public class DeviceMenu : MonoBehaviour
	{
		const float Longest = 0.25f, Furthest = 8; // seconds, pixels
		const float Reach = 12; // metres

		static readonly FieldInfo areShown = AccessTools.Field(typeof(UIPartActionController), "showWindows"), windows = AccessTools.Field(typeof(UIPartActionController), "windows");

		public static bool IsInside
		{
			get
			{
				CameraManager cameras = CameraManager.Instance;
				return HighLogic.LoadedSceneIsFlight && cameras != null && (cameras.currentCameraMode == CameraManager.CameraMode.IVA || cameras.currentCameraMode == CameraManager.CameraMode.Internal);
			}
		}

		bool isDown, isOurs;
		float since;
		Vector3 start;

		void Start() { GameEvents.OnIVACameraKerbalChange.Add(OnOtherEyes); }
		void OnDestroy() { GameEvents.OnIVACameraKerbalChange.Remove(OnOtherEyes); }

		// The game only draws the cabin the kerbal is in. From a freezer you look out into the one around it.
		void OnOtherEyes(Kerbal kerbal) { if (kerbal != null && ModuleCabinDevice.IsHidden(kerbal.InPart)) FreeIva.FreeIva.EnableInternals(); }

		void Update()
		{
			if (!IsInside) { isDown = isOurs = false; return; }
			KeepOpen();
			if (Session.Current != null || FlightDriver.Pause) { isDown = false; return; }
			if (Input.GetMouseButtonDown(1))
			{
				isDown = EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject();
				since = Time.unscaledTime;
				start = Cursor.lockState == CursorLockMode.Locked ? new Vector3(Screen.width / 2f, Screen.height / 2f) : Input.mousePosition;
			}
			else if (isDown && Input.GetMouseButtonUp(1))
			{
				isDown = false;
				bool hasMoved = Cursor.lockState != CursorLockMode.Locked && (Input.mousePosition - start).magnitude > Furthest;
				if (Time.unscaledTime - since <= Longest && !hasMoved) Click(start);
			}
		}

		// The game puts all these menus away while you're inside
		void KeepOpen()
		{
			UIPartActionController controller = UIPartActionController.Instance;
			if (controller == null) return;
			bool hasOne = false;
			foreach (UIPartActionWindow window in (List<UIPartActionWindow>)windows.GetValue(controller)) if (window != null && ModuleCabinDevice.IsHidden(window.part)) hasOne = true;
			if (hasOne == (bool)areShown.GetValue(controller) || (!hasOne && !isOurs)) return;
			areShown.SetValue(controller, isOurs = hasOne);
		}

		public void Click(Vector3 at)
		{
			UIPartActionController controller = UIPartActionController.Instance;
			Camera camera = InternalCamera.Instance == null ? null : InternalCamera.Instance.GetComponentInChildren<Camera>();
			if (controller == null || camera == null) return;
			Room room;
			Item item = Find(camera.ScreenPointToRay(at), out room);
			if (item == null)
			{
				if (isOurs) controller.Deselect(false);
				return;
			}
			if (!item.Device.IsBuilt)
			{
				ModuleInteriorLayout module = ModuleInteriorLayout.On(room.Part);
				ScreenMessages.PostScreenMessage(item.Label + ": " + (item.Device.Done * 100).ToString("0") + "% built" + (module == null || module.Waiting == null ? "" : "\n" + module.Waiting), 5, ScreenMessageStyle.UPPER_CENTER);
				return;
			}
			Part part = Devices.Find(room.Part, item.Device.Id);
			if (part == null) return;
			ModuleCabinDevice.On(part).CheckTransfers();
			Devices.OpenMenu(part);
			KeepOpen();
		}

		// The nearest one the ray goes through, if there's no wall in front of it
		public static Item Find(Ray ray, out Room where)
		{
			where = null;
			Item best = null;
			float nearest = Reach, wall = Wall(ray);
			bool isExact = false;
			foreach (Part part in FlightGlobals.ActiveVessel.parts)
			{
				Room room = part.internalModel == null || !part.internalModel.gameObject.activeInHierarchy ? null : Room.Of(part.internalModel);
				if (room == null) continue;
				foreach (Item item in room.Items)
				{
					if (item.Device == null || item.Gone || item.Body == null) continue;
					float distance;
					if (!Box(ray, item, out distance) || distance > wall) continue;
					float touched = Touch(ray, item);
					bool isTouched = touched < wall;
					if (isTouched) distance = touched;
					if (isExact && !isTouched || isExact == isTouched && distance >= nearest) continue;
					isExact = isTouched;
					nearest = distance;
					best = item;
					where = room;
				}
			}
			return best;
		}

		static bool Box(Ray ray, Item item, out float distance)
		{
			Vector3 from = item.Body.InverseTransformPoint(ray.origin), along = item.Body.InverseTransformVector(ray.direction);
			distance = 0;
			if (item.Bounds.Contains(from)) return true;
			float share;
			if (!item.Bounds.IntersectRay(new Ray(from, along), out share)) return false;
			distance = share / along.magnitude; // (Unity makes the direction one long)
			return distance >= 0;
		}

		// How far away its surface is, by its real shape
		static float Touch(Ray ray, Item item)
		{
			float nearest = float.MaxValue;
			foreach (MeshFilter filter in item.Body.GetComponentsInChildren<MeshFilter>())
			{
				Mesh mesh = filter.sharedMesh;
				if (mesh == null || !mesh.isReadable) continue;
				Vector3 from = filter.transform.InverseTransformPoint(ray.origin), along = filter.transform.InverseTransformVector(ray.direction);
				if (!mesh.bounds.IntersectRay(new Ray(from, along)) && !mesh.bounds.Contains(from)) continue;
				Vector3[] points = mesh.vertices;
				int[] corners = Pieces.AllTriangles(mesh);
				for (int i = 0; i + 2 < corners.Length; i += 3)
				{
					Vector3 a = points[corners[i]], ab = points[corners[i + 1]] - a, ac = points[corners[i + 2]] - a;
					Vector3 p = Vector3.Cross(along, ac);
					float size = Vector3.Dot(ab, p);
					if (size > -1e-12f && size < 1e-12f) continue;
					Vector3 t = from - a, q = Vector3.Cross(t, ab);
					float u = Vector3.Dot(t, p) / size, v = Vector3.Dot(along, q) / size, distance = Vector3.Dot(ac, q) / size;
					if (u >= 0 && v >= 0 && u + v <= 1 && distance > 0 && distance < nearest) nearest = distance;
				}
			}
			return nearest;
		}

		// Seats and other loose things have rough shapes that stick out, so only walls and doors count
		static float Wall(Ray ray)
		{
			float nearest = Reach;
			foreach (RaycastHit hit in Physics.RaycastAll(ray, Reach, 1 << 16, QueryTriggerInteraction.Ignore))
			{
				if (hit.distance >= nearest || hit.collider.GetComponentInParent<InternalModel>() == null || hit.collider.GetComponentInParent<OwnCabin>() != null) continue;
				if (hit.collider.GetComponentInParent<InternalProp>() != null && hit.collider.GetComponentInParent<FreeIva.FreeIvaHatch>() == null) continue;
				nearest = hit.distance + 0.05f; // things stand against walls
			}
			return nearest;
		}
	}

	// A freezer's own cabin means nothing to FreeIva, so it forgets which part the player is in and trips over that later
	[HarmonyPatch(typeof(FreeIva.FreeIva), "SetCurrentPart")]
	static class StillSomewhere
	{
		static readonly FieldInfo where = AccessTools.Field(typeof(CameraManager), "activeInternalPart");

		static void Postfix(InternalModel __0)
		{
			CameraManager cameras = CameraManager.Instance;
			if (cameras != null && __0 != null && ModuleCabinDevice.IsHidden(__0.part) && where.GetValue(cameras) as Part == null) where.SetValue(cameras, __0.part);
		}
	}

	// With a menu open inside, the game would also listen for clicks on the ship's outside, right through the walls
	[HarmonyPatch(typeof(UIPartActionController), "TrySelect")]
	static class NoClicksOutside
	{
		static bool Prefix() { return !DeviceMenu.IsInside; }
	}
}
