using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// The builder used to be a mod of its own, InteriorBuilder. With both installed the game mixes them up.
	static class LeftOver
	{
		class Watcher : MonoBehaviour
		{
			void Awake() { GameEvents.onLevelWasLoadedGUIReady.Add(OnSceneReady); }

			void OnDestroy() { GameEvents.onLevelWasLoadedGUIReady.Remove(OnSceneReady); }

			void OnSceneReady(GameScenes scene)
			{
				if (scene != GameScenes.MAINMENU) return;
				PopupDialog.SpawnPopupDialog(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), "FreeBuildIVA left over", "FreeBuildIVA",
					"InteriorBuilder is part of FreeBuildIVA now. Delete GameData/InteriorBuilder and restart KSP. Your interiors stay as they are.", "OK", true, HighLogic.UISkin);
			}
		}

		public static void Check(MonoBehaviour owner)
		{
			foreach (AssemblyLoader.LoadedAssembly loaded in AssemblyLoader.loadedAssemblies)
			{
				if (loaded.name != "InteriorBuilder") continue;
				Debug.LogError("[FreeBuildIVA] InteriorBuilder is still installed. It's part of FreeBuildIVA now, so delete GameData/InteriorBuilder.");
				owner.gameObject.AddComponent<Watcher>();
				return;
			}
		}
	}
}
