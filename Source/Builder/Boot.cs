using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	[KSPAddon(KSPAddon.Startup.Instantly, true)]
	public class Boot : MonoBehaviour
	{
		public static Boot Instance;

		bool isFilling;

		// Gathering the parts list takes a while with many mods, so it starts as soon as the VAB opens and never has to start over
		public void FillList()
		{
			if (isFilling) return;
			isFilling = true;
			StartCoroutine(Catalog.Build());
		}

		System.Collections.IEnumerator FillSoon()
		{
			yield return new WaitForSecondsRealtime(4);
			FillList();
		}

		// (the game only takes methods of an object here, not static ones)
		void OnPartsKnown() { DeviceParts.Prepare(); Domes.FurnishDeck(); HubDoor.Open(); Domes.OpenWalls(); }
		// In a career every part has to be paid for once, and nobody can do that for one that's in no list
		static void OwnSwitch()
		{
			if (ResearchAndDevelopment.Instance == null) return;
			AvailablePart info = PartLoader.getPartInfoByName(Lamp.SwitchPart);
			ProtoTechNode tech = info == null ? null : ResearchAndDevelopment.Instance.GetTechState(info.TechRequired);
			if (tech != null && tech.partsPurchased != null && !tech.partsPurchased.Contains(info)) tech.partsPurchased.Add(info);
		}

		void OnOptionsClosed() { Cheats.Forget(); }

		void OnSceneReady(GameScenes scene)
		{
			Domes.FurnishDeck();
			HubDoor.Open();
			Domes.OpenWalls();
			OwnSwitch();
			if (scene == GameScenes.EDITOR && !isFilling) StartCoroutine(FillSoon());
		}

		void Start()
		{
			Instance = this;
			DontDestroyOnLoad(gameObject);
			GameEvents.onLevelWasLoadedGUIReady.Add(OnSceneReady);
			GameEvents.OnPartLoaderLoaded.Add(OnPartsKnown);
			GameEvents.OnGameSettingsApplied.Add(OnOptionsClosed);
			LeftOver.Check(this);
			try
			{
				Harmony harmony = new Harmony("FreeBuildIVA");
				harmony.PatchAll(typeof(Boot).Assembly);
				Freezers.Hook(harmony);
				Choices.Ask = Way.Answer;
				Choices.AskSide = Way.AnswerSide;
				OpenDoorways.Log(OpenDoorways.Version + " ready");
			}
			catch (Exception error) { Debug.LogError("[FreeBuildIVA] couldn't hook into the game, saved interiors won't show in flight: " + error); }
		}
	}

	// The game is about to set up a real cabin: put the player's changes in first, so crew get the right seats
	[HarmonyPatch(typeof(InternalModel), "Initialize")]
	static class CabinSetup
	{
		static void Prefix(InternalModel __instance, Part p)
		{
			try
			{
				if (__instance == null || p == null || Room.Of(__instance) != null) return;
				ModuleInteriorLayout module = ModuleInteriorLayout.On(p);
				Layout layout = module == null ? null : module.Find(__instance.internalName);
				bool hasHold = Hold.IsIn(__instance);
				if (layout == null && !hasHold) return;
				Settings.Load();
				using (new Workbench(__instance.transform))
				{
					Room room = Room.Create(__instance, p, true);
					if (hasHold) Hold.Install(room);
					if (layout == null) return;
					room.Apply(layout, true);
				}
				Debug.Log("[FreeBuildIVA] " + __instance.internalName + ": " + layout.Changes.Count + " changes, " + __instance.seats.Count + " seats");
			}
			catch (Exception error) { Debug.LogError("[FreeBuildIVA] couldn't rebuild " + __instance.internalName + ": " + error); }
		}

		// When a ship docks, the game sets its cabins up once more. Every hatch signs itself in with FreeIva again, so they're all
		// there twice, and so are the exits that were taken out.
		static void Tidy(InternalModel model)
		{
			FreeIva.InternalModuleFreeIva module = FreeIva.InternalModuleFreeIva.GetForModel(model);
			if (module == null) return;
			HashSet<FreeIva.FreeIvaHatch> seen = new HashSet<FreeIva.FreeIvaHatch>();
			Room room = Room.Of(model);
			if (room != null) foreach (Room.HatchInfo hatch in room.Hatches) if (hatch.IsSealed && hatch.Hatch != null) seen.Add(hatch.Hatch);
			module.Hatches.RemoveAll(hatch => hatch == null || !seen.Add(hatch));
		}

		// once FreeIva has set up its hatches
		static void Postfix(InternalModel __instance, Part p)
		{
			try
			{
				Tidy(__instance);
				if (HighLogic.LoadedSceneIsFlight)
				{
					OwnCabin.Watch(p, __instance);
					Freezers.NewCabin(p);
				}
				if (p != null) Domes.TakeOff(__instance, p);
				Domes.CloseWalls(__instance, p);
				Room room = Room.Of(__instance);
				if (room == null && p != null && Elevator.IsIn(__instance)) room = Room.Create(__instance, p, true);
				if (room == null) return;
				room.SealExits();
				Elevator.Install(room);
			}
			catch (Exception error) { Debug.LogError("[FreeBuildIVA] couldn't close an exit: " + error); }
		}
	}

	// The crew tab in the VAB counts seats from the part's blueprint. Count the ones that are really there.
	[HarmonyPatch(typeof(PartCrewManifest), "FromConfigNode")]
	static class CrewTab
	{
		static void Postfix(ConfigNode node, PartCrewManifest __result)
		{
			try
			{
				if (__result == null || __result.PartInfo == null) return;
				string interior = __result.PartInfo.internalConfig == null ? null : __result.PartInfo.internalConfig.GetValue("name");
				foreach (ConfigNode module in node.GetNodes("MODULE"))
				{
					if (module.GetValue("name") != "ModuleInteriorLayout") continue;
					ConfigNode[] all = module.GetNodes(ModuleInteriorLayout.LayoutNode);
					foreach (ConfigNode saved in all)
					{
						if (saved.GetValue("name") != interior && all.Length > 1) continue;
						Settings.Load();
						int wanted = ModuleInteriorLayout.CapacityWith(__result.PartInfo, Layout.Load(saved));
						if (wanted == __result.partCrew.Length) return;
						string[] seats = new string[wanted];
						for (int i = 0; i < wanted; ++i) seats[i] = i < __result.partCrew.Length ? __result.partCrew[i] : "";
						__result.partCrew = seats;
						return;
					}
				}
			}
			catch (Exception error) { Debug.LogError("[FreeBuildIVA] crew tab: " + error); }
		}
	}

	// When the ship changes, the game carries the old crew list over. Make it as long as the new one.
	[HarmonyPatch(typeof(VesselCrewManifest), "UpdatePartManifest")]
	static class CrewList
	{
		static void Prefix(VesselCrewManifest __instance, uint __0, PartCrewManifest __1)
		{
			try
			{
				PartCrewManifest now = __instance.GetPartCrewManifest(__0);
				if (now == null || __1 == null || now == __1 || now.partCrew == null || __1.partCrew == null || now.partCrew.Length == __1.partCrew.Length) return;
				string[] seats = new string[now.partCrew.Length];
				List<string> standing = new List<string>();
				for (int i = 0; i < __1.partCrew.Length; ++i)
				{
					if (i < seats.Length) seats[i] = __1.partCrew[i];
					else if (!string.IsNullOrEmpty(__1.partCrew[i])) standing.Add(__1.partCrew[i]);
				}
				for (int i = 0; i < seats.Length; ++i)
				{
					if (seats[i] == null) seats[i] = "";
					if (seats[i] != "" || standing.Count == 0) continue;
					seats[i] = standing[0]; // someone lost their seat, but there's a free one
					standing.RemoveAt(0);
				}
				__1.partCrew = seats;
			}
			catch (Exception error) { Debug.LogError("[FreeBuildIVA] crew list: " + error); }
		}
	}

	// The game refuses seat numbers past the blueprint's, and trips over ones that were taken out
	[HarmonyPatch(typeof(PartCrewManifest), "AddCrewToSeat")]
	static class SeatCrew
	{
		static bool Prefix(PartCrewManifest __instance, ProtoCrewMember crew, int seatIndex)
		{
			if (__instance.partCrew == null || seatIndex < 0 || __instance.PartInfo == null) return true;
			if (seatIndex >= __instance.partCrew.Length) return __instance.partCrew.Length == __instance.PartInfo.partPrefab.CrewCapacity;
			if (seatIndex <= __instance.PartInfo.partPrefab.CrewCapacity) return true;
			__instance.partCrew[seatIndex] = crew.name;
			Traverse.Create(__instance.vcm).Method("SetCrewMember", new[] { typeof(string), typeof(PartCrewManifest) }).GetValue(crew.name, __instance);
			if (crew.InventoryNode == null) crew.SetDefaultInventory();
			if (HighLogic.LoadedSceneIsEditor) GameEvents.onEditorShipCrewModified.Fire(__instance.vcm);
			return false;
		}
	}

	[HarmonyPatch(typeof(PartCrewManifest), "RemoveCrewFromSeat")]
	static class UnseatCrew
	{
		static bool Prefix(PartCrewManifest __instance, int seatIndex)
		{
			if (__instance.partCrew == null || seatIndex < 0 || __instance.PartInfo == null) return true;
			if (seatIndex >= __instance.partCrew.Length) return __instance.partCrew.Length == __instance.PartInfo.partPrefab.CrewCapacity;
			if (seatIndex <= __instance.PartInfo.partPrefab.CrewCapacity) return true;
			string name = __instance.partCrew[seatIndex];
			__instance.partCrew[seatIndex] = "";
			Traverse.Create(__instance.vcm).Method("RemoveCrewMember", new[] { typeof(string) }).GetValue(name);
			if (HighLogic.LoadedSceneIsEditor) GameEvents.onEditorShipCrewModified.Fire(__instance.vcm);
			return false;
		}
	}

	// When a saved ship is loaded, its cabins are still attached to parts that stand wherever the ship is on the planet.
	// That can be thousands of kilometres from the centre of the world, and numbers that large have no room for millimetres.
	// So take a cabin to the middle while working on it, and put it back afterwards. It stays switched on or off as it was.
	class Workbench : IDisposable
	{
		readonly Transform cabin, home;
		readonly GameObject holder;

		public Workbench(Transform cabin)
		{
			this.cabin = cabin;
			home = cabin.parent;
			if (home == null) return;
			holder = new GameObject("InteriorBuilder workbench");
			holder.SetActive(cabin.gameObject.activeInHierarchy || !cabin.gameObject.activeSelf);
			cabin.SetParent(holder.transform, false);
		}

		public void Dispose()
		{
			if (holder == null) return;
			cabin.SetParent(home, false);
			UnityEngine.Object.Destroy(holder);
		}
	}
}
