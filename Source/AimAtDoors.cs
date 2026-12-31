// FreeIva offers whichever hatch is nearest to where you look. Where two of them are close together, like the two ends of a docking port,
// that could be the open one next to the shut door right in front of you: "Close hatch", and the door stays shut. A door you
// can open goes first now. To close one, look at it where there's no shut one in the way.

using System.Reflection;
using FreeIva;
using HarmonyLib;
using UnityEngine;

namespace FreeBuildIVA
{
	[HarmonyPatch]
	static class AimAtDoors
	{
		static MethodInfo consider;

		static bool Prepare()
		{
			if (consider == null) consider = typeof(KerbalIvaAddon).GetMethod("ConsiderHatch", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
			ParameterInfo[] given = consider == null ? null : consider.GetParameters();
			if (given != null && given.Length == 3 && given[0].Name == "targetedHatch" && given[1].Name == "closestDistance" && given[2].Name == "newHatch") return true;
			Debug.LogWarning("[FreeBuildIVA] this version of FreeIva picks hatches differently, leaving that as it is");
			return false;
		}

		static MethodBase TargetMethod() { return consider; }

		static bool Prefix(KerbalIvaAddon __instance, ref FreeIvaHatch targetedHatch, ref float closestDistance, FreeIvaHatch newHatch)
		{
			if (!newHatch.enabled || newHatch == targetedHatch || targetedHatch != null && closestDistance <= 0) return false;
			float distance = FreeIva.Settings.MaxInteractDistance;
			bool isAimedAt = false;
			if (newHatch.HandleTransforms == null || newHatch.HandleTransforms.Length == 0) isAimedAt = __instance.IsTargeted(newHatch.transform, newHatch.transform.position, ref distance);
			else foreach (Transform handle in newHatch.HandleTransforms)
			{
				if (handle == null) continue;
				float most = FreeIva.Settings.MaxInteractDistance;
				if (Domes.IsPointedAt(handle) && __instance.IsTargeted(newHatch.transform, handle.position, ref most))
				{
					targetedHatch = newHatch;
					closestDistance = 0; // nothing beats this
					return false;
				}
				isAimedAt |= __instance.IsTargeted(newHatch.transform, handle.position, ref distance);
			}
			if (!isAimedAt) return false;
			// (an open doorway with a sliding door counts as much as a shut door: there's no door standing around to aim at)
			bool isShut = CanOpen(newHatch) || IsSliding(newHatch), wasShut = targetedHatch != null && (CanOpen(targetedHatch) || IsSliding(targetedHatch));
			if (targetedHatch != null && (isShut == wasShut ? distance >= closestDistance : wasShut)) return false;
			targetedHatch = newHatch;
			closestDistance = distance;
			return false;
		}

		static bool IsSliding(FreeIvaHatch hatch) { return hatch.GetComponent<SlidingDoor>() != null; }

		static bool CanOpen(FreeIvaHatch hatch) { return !hatch.IsOpen && !hatch.DesiredOpen && hatch.GetInteraction() == FreeIvaHatch.Interaction.Open; }
	}
}
