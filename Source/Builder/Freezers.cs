using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// DeepFreeze is made for freezers on the outside of a ship. When it freezes or thaws somebody while you're inside, it moves
	// your view into the freezer, throws you out of the ship or puts you back in your seat. With a freezer that stands in a
	// cabin, you stay where you are and watch.
	public static class Freezers
	{
		static FieldInfo freezing, thawing, inCabin, inPod;
		static MethodInfo cabinMade, resetPods;
		static FieldInfo podsClosed;
		static MethodInfo checkPortrait;
		static readonly MethodInfo lookThrough = AccessTools.Method(typeof(FreeIva.KerbalIvaAddon), "SetCameraIVA");
		static readonly List<KeyValuePair<PartModule, Kerbal>> portraits = new List<KeyValuePair<PartModule, Kerbal>>();

		public static void Hook(Harmony harmony)
		{
			Type type = null;
			foreach (AssemblyLoader.LoadedAssembly loaded in AssemblyLoader.loadedAssemblies) if (type == null) type = loaded.assembly.GetType("DF.DeepFreezer");
			if (type == null) return;
			freezing = AccessTools.Field(type, "IsFreezeActive");
			thawing = AccessTools.Field(type, "IsThawActive");
			inCabin = AccessTools.Field(type, "vesselisinIVA");
			inPod = AccessTools.Field(type, "vesselisinInternal");
			cabinMade = AccessTools.Method(type, "InternalModelCreated");
			resetPods = AccessTools.Method(type, "resetCryopods");
			podsClosed = AccessTools.Field(type, "cryopodstateclosed");
			checkPortrait = AccessTools.Method(type, "checkPortraitRegistered");
			Before(harmony, type, "setIVAFrzrCam", "Stay");
			Before(harmony, type, "fireOnVesselChange", "Stay");
			Before(harmony, type, "checkPortraitRegistered", "NotNow");
			Before(harmony, type, "FreezeKerbalConfirm", "HandOver");
		}

		static void Before(Harmony harmony, Type type, string theirs, string ours)
		{
			MethodInfo method = AccessTools.Method(type, theirs);
			if (method == null) { Debug.LogWarning("[FreeBuildIVA] this DeepFreeze has no " + theirs + ", your view may jump when it freezes somebody"); return; }
			harmony.Patch(method, new HarmonyMethod(AccessTools.Method(typeof(Freezers), ours)));
		}

		static bool IsWatched(PartModule freezer) { return DeviceMenu.IsInside && ModuleCabinDevice.IsHidden(freezer.part); }

		static bool Stay(PartModule __instance) { return !IsWatched(__instance); }

		// This makes every cabin anew to get a missing portrait, and the view would be gone with them. There are no portraits
		// inside anyway, so it can wait.
		static bool NotNow(PartModule __instance, Kerbal __0)
		{
			if (!IsWatched(__instance)) return true;
			portraits.Add(new KeyValuePair<PartModule, Kerbal>(__instance, __0));
			return false;
		}

		public static void CatchUp()
		{
			if (portraits.Count == 0 || CameraManager.Instance == null || CameraManager.Instance.currentCameraMode != CameraManager.CameraMode.Flight) return;
			KeyValuePair<PartModule, Kerbal>[] missed = portraits.ToArray();
			portraits.Clear();
			foreach (KeyValuePair<PartModule, Kerbal> each in missed) if (each.Key != null && each.Value != null) { checkPortrait.Invoke(each.Key, new object[] { each.Value }); return; } // one makes all of them
		}

		// The kerbal is about to be frozen. If you're looking through their eyes, somebody else has to take over.
		static void HandOver(PartModule __instance, ProtoCrewMember __0)
		{
			if (!IsWatched(__instance)) return;
			if (CameraManager.Instance.IVACameraActiveKerbal != null && CameraManager.Instance.IVACameraActiveKerbal == __0.KerbalRef)
			{
				Kerbal next = AwakeNear(__instance.part, __0);
				if (next == null) CameraManager.Instance.SetCameraFlight(); else lookThrough.Invoke(null, new object[] { next });
			}
			if (inCabin != null) inCabin.SetValue(__instance, false); // it finds out again by itself
			if (inPod != null) inPod.SetValue(__instance, false);
		}

		static Kerbal AwakeNear(Part freezer, ProtoCrewMember but)
		{
			List<ProtoCrewMember> crew = new List<ProtoCrewMember>();
			if (freezer.parent != null) crew.AddRange(freezer.parent.protoModuleCrew);
			crew.AddRange(freezer.vessel.GetVesselCrew());
			foreach (ProtoCrewMember each in crew) if (each != but && each.KerbalRef != null && each.KerbalRef.InPart != null && each.seat != null) return each.KerbalRef;
			return null;
		}

		public static PartModule On(Part part)
		{
			foreach (PartModule module in part.Modules) if (module.moduleName == "DeepFreezer") return module;
			return null;
		}

		// FreeIva makes cabins too, and DeepFreeze doesn't notice. It has to find the lid and the window again, and put them the way
		// they should be: a new pod is closed, whoever is or isn't in there.
		public static void NewCabin(Part part)
		{
			PartModule freezer = cabinMade == null || resetPods == null || podsClosed == null || !ModuleCabinDevice.IsHidden(part) || !ModuleCabinDevice.On(part).IsBorrowed ? null : On(part);
			if (freezer != null) freezer.StartCoroutine(Reset(freezer));
		}

		static System.Collections.IEnumerator Reset(PartModule freezer)
		{
			yield return null;
			yield return null;
			if (freezer == null || freezer.part.internalModel == null || IsBusy(freezer.part)) yield break;
			cabinMade.Invoke(freezer, null);
			bool[] closed = podsClosed.GetValue(freezer) as bool[];
			if (closed == null) yield break;
			for (int i = 0; i < closed.Length; ++i) closed[i] = true;
			resetPods.Invoke(freezer, new object[] { false });
		}

		// Somebody is being frozen or thawed right now
		public static bool IsBusy(Part part)
		{
			PartModule freezer = freezing == null || part == null ? null : On(part);
			return freezer != null && ((bool)freezing.GetValue(freezer) || (bool)thawing.GetValue(freezer));
		}
	}
}
