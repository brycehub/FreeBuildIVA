using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace FreeBuildIVA.Builder
{
	// The game's science lab counts the scientists who sit in it. A lab bench has no seats of its own, so there it's the
	// scientists in the cabin it stands in.
	[HarmonyPatch]
	static class LabCrew
	{
		static bool IsBench(Part part) { return part != null && part.parent != null && part.CrewCapacity == 0 && ModuleCabinDevice.IsHidden(part); }

		static IEnumerable<MethodBase> TargetMethods()
		{
			yield return AccessTools.Method(typeof(ModuleScienceLab), "IsOperational");
			yield return AccessTools.Method(typeof(ModuleScienceLab), "updateModuleUI");
			yield return AccessTools.Method(typeof(ModuleScienceConverter), "GetScientists");
		}

		static void Prefix(PartModule __instance, out List<ProtoCrewMember> __state)
		{
			__state = null;
			Part part = __instance.part;
			if (!IsBench(part) || part.protoModuleCrew == part.parent.protoModuleCrew) return; // one of these calls another
			__state = part.protoModuleCrew;
			part.protoModuleCrew = part.parent.protoModuleCrew;
		}

		static void Finalizer(PartModule __instance, List<ProtoCrewMember> __state)
		{
			if (__state != null) __instance.part.protoModuleCrew = __state;
		}

		// Nobody can work in two places at once: with more labs in a cabin, each gets its share
		[HarmonyPatch(typeof(ModuleScienceConverter), "GetScientists")]
		static class Sharing
		{
			static void Postfix(ModuleScienceConverter __instance, ref float __result)
			{
				if (!IsBench(__instance.part)) return;
				int labs = __instance.part.parent.FindModuleImplementing<ModuleScienceConverter>() == null ? 0 : 1;
				foreach (Part child in __instance.part.parent.children) if (IsBench(child) && child.FindModuleImplementing<ModuleScienceConverter>() != null) ++labs;
				if (labs > 1) __result /= labs;
			}
		}
	}
}
