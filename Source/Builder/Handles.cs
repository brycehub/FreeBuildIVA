using System;
using EditorGizmos;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// The VAB's own arrows and rings, put to work on furniture
	public class Handles
	{
		const int Layer = 3; // unused by the game

		GameObject pivot;
		Camera overlay, view;
		GizmoOffset arrows;
		GizmoRotate rings;
		Item item;
		Vector3 grip; // the object's place as seen from the pivot
		Quaternion hold;
		bool isDragging, wasSnap;
		float size;
		static bool isSnapSaved;

		public bool IsBusy
		{
			get
			{
				return (arrows != null && (arrows.IsDragging || arrows.GetMouseOverGizmo)) || (rings != null && (rings.IsDragging || rings.GetMouseOverGizmo));
			}
		}

		public void Hold(Item what, Tools tool, bool snap, Camera camera, Action started, Action finished)
		{
			Drop();
			item = what;
			pivot = new GameObject("InteriorBuilder pivot");
			pivot.transform.SetParent(item.Room.Root, false);
			SetSnap(snap);
			Follow();
			Action begin = () => { if (!isDragging) { isDragging = true; started(); } }; // it keeps the grip from Follow, so it goes along when the handles jump to the grid
			Action end = () => { Carry(); isDragging = false; finished(); Follow(); };
			if (tool == Tools.Move)
			{
				arrows = GizmoOffset.Attach(pivot.transform, Quaternion.identity, moved => { begin(); pivot.transform.position = arrows.transform.position; Carry(); }, moved => { begin(); pivot.transform.position = arrows.transform.position; end(); }, camera);
				// the VAB's steps of 20 cm are too big in here
				SetStep("gridSnapInterval", Settings.SnapStep);
				SetStep("gridSnapIntervalFine", Settings.SnapStep / 5);
			}
			else
			{
				rings = GizmoRotate.Attach(pivot.transform, pivot.transform.position, Quaternion.identity, turned => { begin(); pivot.transform.rotation = turned * rings.HostRot0; Carry(); }, turned => { begin(); pivot.transform.rotation = turned * rings.HostRot0; end(); }, camera);
			}
			GameObject shown = arrows != null ? arrows.gameObject : rings.gameObject;
			foreach (Transform part in shown.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = Layer;
			for (int i = 0; i < 32; ++i) Physics.IgnoreLayerCollision(Layer, i, true);
			// The game's own sizing goes by the tangent of the whole view angle. At 90 degrees, zoomed out all the way in a
			// cabin, that's endless, and the handles are gone.
			size = 0;
			foreach (ScreenSpaceObjectScaling scaling in shown.GetComponentsInChildren<ScreenSpaceObjectScaling>(true))
			{
				size = Mathf.Max(size, scaling.GetScreenSize());
				scaling.enabled = false;
			}
			ShowThrough(camera);
		}

		void SetStep(string field, float step)
		{
			System.Reflection.FieldInfo info = typeof(GizmoOffset).GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
			if (info != null) info.SetValue(arrows, step);
		}

		// The handles sit inside the furniture, so they get a camera of their own that draws them on top
		void ShowThrough(Camera camera)
		{
			view = camera;
			if (overlay == null)
			{
				overlay = new GameObject("InteriorBuilder handle camera").AddComponent<Camera>();
				overlay.clearFlags = CameraClearFlags.Depth;
				overlay.cullingMask = overlay.eventMask = 1 << Layer;
				overlay.renderingPath = RenderingPath.Forward;
				overlay.allowHDR = overlay.allowMSAA = false;
			}
			overlay.transform.SetParent(camera.transform, false);
			Update();
		}

		public void Update()
		{
			if (overlay == null || view == null) return;
			overlay.fieldOfView = view.fieldOfView;
			overlay.nearClipPlane = view.nearClipPlane;
			overlay.farClipPlane = view.farClipPlane;
			overlay.depth = view.depth + 1;
			Transform shown = arrows != null ? arrows.transform : rings != null ? rings.transform : null;
			if (shown == null || size <= 0) return;
			// as big on screen as at a normal zoom
			float away = Vector3.Dot(shown.position - view.transform.position, view.transform.forward);
			shown.localScale = Vector3.one * (size / Mathf.Min(Screen.height, 1080) * 3 * Mathf.Tan(view.fieldOfView * 0.5f * Mathf.Deg2Rad) * Mathf.Max(0.05f, away));
		}

		void Grip()
		{
			grip = pivot.transform.InverseTransformPoint(item.Body.position);
			hold = Quaternion.Inverse(pivot.transform.rotation) * item.Body.rotation;
		}

		void Carry()
		{
			item.Body.position = pivot.transform.TransformPoint(grip);
			item.Body.rotation = pivot.transform.rotation * hold;
		}

		// Back to the middle of the object after it was moved some other way
		public void Follow()
		{
			if (pivot == null || item == null) return;
			pivot.transform.position = item.Center;
			pivot.transform.rotation = item.Room.Root.rotation * item.Room.TurnTo(item.Room.Root.InverseTransformPoint(item.Center));
			if (arrows != null) arrows.transform.position = pivot.transform.position;
			if (rings != null) rings.transform.position = pivot.transform.position;
			Grip();
		}

		public void SetSnap(bool snap)
		{
			if (!isSnapSaved) { wasSnap = GameSettings.VAB_USE_ANGLE_SNAP; isSnapSaved = true; }
			GameSettings.VAB_USE_ANGLE_SNAP = snap;
			if (GameEvents.onEditorSnapModeChange != null) GameEvents.onEditorSnapModeChange.Fire(snap);
		}

		public void Drop()
		{
			if (arrows != null) arrows.Detach();
			if (rings != null) rings.Detach();
			arrows = null;
			rings = null;
			if (pivot != null) UnityEngine.Object.Destroy(pivot);
			pivot = null;
			if (overlay != null) UnityEngine.Object.Destroy(overlay.gameObject);
			overlay = null;
			item = null;
			isDragging = false;
			if (isSnapSaved)
			{
				isSnapSaved = false;
				GameSettings.VAB_USE_ANGLE_SNAP = wasSnap;
				if (GameEvents.onEditorSnapModeChange != null) GameEvents.onEditorSnapModeChange.Fire(wasSnap);
			}
		}
	}
}
