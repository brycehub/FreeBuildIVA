using HarmonyLib;
using FreeIva;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// While walking around inside, a key opens the builder. FreeIva lists it with its own controls.
	[KSPAddon(KSPAddon.Startup.Flight, false)]
	public class InsideMenu : MonoBehaviour
	{
		static bool IsWalking
		{
			get { return CameraManager.Instance != null && CameraManager.Instance.currentCameraMode == CameraManager.CameraMode.IVA && KerbalIvaAddon.Instance != null && !KerbalIvaAddon.Instance.buckled; }
		}

		static Part PartHere
		{
			get
			{
				Part part = FreeIva.FreeIva.CurrentPart;
				return ModuleInteriorLayout.On(part) == null ? null : part;
			}
		}

		void Start()
		{
			Settings.Load();
			StartCoroutine(LookAfter());
		}

		// Another mod can put the original walls back, for instance after undocking. Take out again what the player took out.
		System.Collections.IEnumerator LookAfter()
		{
			while (true)
			{
				yield return new WaitForSecondsRealtime(2);
				Vessel vessel = FlightGlobals.ActiveVessel;
				if (Session.Current != null || vessel == null || CameraManager.Instance == null || CameraManager.Instance.currentCameraMode != CameraManager.CameraMode.IVA || JoinedView.IsBusy) continue;
				foreach (Part part in vessel.parts)
				{
					foreach (Room room in Ring.RoomsIn(part)) room.Recheck();
				}
			}
		}

		public static bool CanOpen { get { return Session.Current == null && IsWalking && !FlightDriver.Pause && PartHere != null; } }

		// in the cabin the player is in
		public static bool HasDevices
		{
			get
			{
				Part part = FreeIva.FreeIva.CurrentPart;
				if (part != null) foreach (Part child in part.children) if (ModuleCabinDevice.IsHidden(child)) return true;
				return false;
			}
		}

		public static bool HasLamps
		{
			get
			{
				Part part = FreeIva.FreeIva.CurrentPart;
				if (part != null) foreach (Part child in part.children) if (ModuleCabinDevice.IsHidden(child) && child.FindModuleImplementing<ModuleLight>() != null) return true;
				return false;
			}
		}

		void Update()
		{
			MouseKey.Update();
			if (Session.Current == null && IsWalking && !FlightDriver.Pause) Lamp.CheckKey();
			if (Input.GetKeyDown(Settings.OpenKey) && CanOpen && !Typing.IsOn) Open();
		}

		void Open()
		{
			if (Session.Current == null) Session.Open(PartHere);
		}
	}

	// The box with FreeIva's controls gets one more line
	[HarmonyPatch(typeof(GuiUtils), "label")]
	static class ControlsBox
	{
		static string after, looking;
		static bool isShown, hasDevices, hasLamps, hasMouseKey;

		static void Prefix(string displayText, ref object __1)
		{
			if (looking == null) looking = KSP.Localization.Localizer.Format("#FreeIVA_Tutorial_MouseLook");
			if (Settings.HoldToLook && displayText == looking) __1 = "Hold Right Click";
		}

		static void Postfix(string displayText)
		{
			if (after == null) after = KSP.Localization.Localizer.Format("#FreeIVA_Tutorial_ReturnSeat");
			if (displayText != after) return;
			// has to be the same for both rounds a window is drawn in
			if (Event.current.type == EventType.Layout) { isShown = InsideMenu.CanOpen; hasDevices = Session.Current == null && InsideMenu.HasDevices; hasLamps = Session.Current == null && InsideMenu.HasLamps; hasMouseKey = MouseKey.IsUsed; }
			if (hasMouseKey) GuiUtils.label("Grab or free the mouse", Settings.MouseKey);
			if (isShown) GuiUtils.label("Edit interior", Settings.OpenKey);
			if (hasDevices) GuiUtils.label("Equipment menu", "Right Click");
			if (hasLamps) GuiUtils.label("Lights", GameSettings.HEADLIGHT_TOGGLE.primary.code);
		}
	}
}
