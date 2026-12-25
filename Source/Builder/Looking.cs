using HarmonyLib;

namespace FreeBuildIVA.Builder
{
	// Inside, the game grabs the mouse with every right click and lets go of it with the next one. With menus to click on that's
	// a nuisance, so here it works like outside: hold the button to look around, let go and the mouse is yours again.
	// The game's key for it (backslash) still grabs it until you click.
	[HarmonyPatch(typeof(InternalCamera), "Update")]
	static class LookingInside
	{
		public static bool IsNow;

		static void Prefix() { IsNow = Settings.HoldToLook; }
		static void Finalizer() { IsNow = false; }
	}

	[HarmonyPatch(typeof(CameraMouseLook), "GetMouseLook")]
	static class NoGrabbing
	{
		static void Prefix(ref bool __0) { if (LookingInside.IsNow) __0 = false; }
	}
}
