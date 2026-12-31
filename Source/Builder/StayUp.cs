using FreeIva;
using HarmonyLib;

namespace FreeBuildIVA.Builder
{
	// FreeIva sends you back to your seat with the game's camera key, C, whatever else is going on. Not while that's a letter
	// in the search box, and not while you're building either.
	[HarmonyPatch(typeof(KerbalIvaAddon), "ReturnToSeat")]
	static class StayUp
	{
		static bool Prefix(KerbalIvaAddon __instance)
		{
			if (Session.Current == null && !Typing.IsOn) return true;
			bool isKey = GameSettings.CAMERA_MODE.GetKeyDown(true), isThere = __instance.ActiveKerbal != null && __instance.ActiveKerbal.KerbalRef != null;
			return !isKey || !isThere; // FreeIva also calls this when somebody is gone
		}
	}
}
