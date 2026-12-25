using HarmonyLib;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Inside, the game grabs the mouse with every right click and lets go of it with the next one. With menus to click on that's
	// a nuisance, so what a right click does is up to DeviceMenu. Holding the button always looks around.
	// Tab grabs it and gives it back, for looking around without holding a button. The game's own key for that (backslash) works too.
	[HarmonyPatch(typeof(InternalCamera), "Update")]
	static class LookingInside
	{
		public static bool IsNow;

		static void Prefix() { IsNow = true; }
		static void Finalizer() { IsNow = false; }
	}

	[HarmonyPatch(typeof(CameraMouseLook), "GetMouseLook")]
	static class NoGrabbing
	{
		static void Prefix(ref bool __0) { if (LookingInside.IsNow) __0 = false; }
	}

	static class MouseKey
	{
		public static bool IsUsed { get { return Settings.MouseKey != KeyCode.None && DeviceMenu.IsInside && Session.Current == null; } }

		static bool isHeld; // we grabbed it

		public static void Update()
		{
			if (isHeld && !DeviceMenu.IsInside) Free(); // outside it's needed for other things
			if (!Input.GetKeyDown(Settings.MouseKey) || !IsUsed || FlightDriver.Pause || Typing.IsOn) return;
			isHeld = !CameraMouseLook.MouseLocked;
			CameraMouseLook.SetMouseLook(isHeld);
		}

		public static void Free()
		{
			isHeld = false;
			if (CameraMouseLook.MouseLocked) CameraMouseLook.SetMouseLook(false);
		}
	}
}
