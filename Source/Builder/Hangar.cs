using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// The little pictures the VAB has on its tabs and tool buttons. They're looked up by name, so a theme that replaces them
	// changes these too. Most are only in memory once the hangar has been open; for those there's a similar one that comes
	// with the parts list and is always there.
	public static class Hangar
	{
		static readonly Dictionary<string, Texture2D> tabs = new Dictionary<string, Texture2D>();
		static readonly Dictionary<string, Sprite> tools = new Dictionary<string, Sprite>();

		static readonly Dictionary<string, string[]> pictures = new Dictionary<string, string[]>
		{
			{ Catalog.Seats, new[] { "crew_selected", "R&D_node_icon_evatech" } },
			{ Catalog.Building, new[] { "structural_selected", "R&D_node_icon_generalconstruction" } },
			{ Catalog.Equipment, new[] { "symbol_funds_green", "RDicon_electrics" } },
			{ Catalog.Living, new[] { null, "R&D_node_icon_start" } },
			{ Catalog.Storage, new[] { "cargo_selected", "cargo_part" } },
			{ Catalog.Science, new[] { "science_selected", "R&D_node_icon_advsciencetech" } },
			{ Catalog.Screens, new[] { null, "R&D_node_icon_electronics" } },
			{ Catalog.Lights, new[] { null, "R&D_node_icon_sciencetech" } },
			{ Catalog.Fittings, new[] { "utility_selected", "R&D_node_icon_generic" } },
			{ Catalog.Decor, new[] { "decals_selected", "variant" } },
			{ Catalog.Flags, new[] { "create-flag", null } },
			{ Catalog.Controls, new[] { "cmdctrl_selected", "R&D_node_icon_flightcontrol" } },
			{ Catalog.BuiltIn, new[] { "module_selected", "deployable_part" } },
			{ Catalog.ShipParts, new[] { "subassemblies_selected", "RDicon_commandmodules" } },
			{ Catalog.All, new[] { null, "inventory_part" } }
		};

		static readonly string[] wanted =
		{
			"UiElements_placeOn", "UiElements_placeOff", "UiElements_moveOn", "UiElements_moveOff", "UiElements_rotateOn", "UiElements_rotateOff",
			"button_back_normal", "button_back_over", "button_back_active", "button_back_disabled", "button_next_normal", "button_next_over", "button_next_active", "button_next_disabled",
			"gen_btn_left_normal", "gen_btn_left_over", "gen_btn_left_active", "gen_btn_left_disabled", "gen_btn_right_normal", "gen_btn_right_over", "gen_btn_right_active", "gen_btn_right_disabled",
			"EditorButtons_exit_0", "EditorButtons_exit_1", "EditorButtons_exit_2", "EditorButtons_exit_3",
			"EditorButtons_Symmetry_norm_0", "EditorButtons_Symmetry_hover_0", "EditorButtons_Symmetry_act_0", "EditorButtons_Symmetry_disabled_0",
			"EditorButtons_MirrorSymmetry_stateMap_0", "EditorButtons_MirrorSymmetry_stateMap_1", "angleSnaps_stateMap00", "angleSnaps_stateMap01",
			"EditorButtons_viewOptions_CoM02_0", "EditorButtons_viewOptions_CoM12_0",
			"edcat_bg", "edcat_btn_generic_normal", "edcat_btn_generic_over", "edcat_btn_generic_active",
			"PartListBackground", "PartItem_Normal", "PartItem_Over", "panel4_5c626e_d_r124", "partListFooter2", "scrollbarVbg", "scrollbarVknob"
		};

		// Going through everything in memory takes a moment, so only when the panel opens, and only while something's missing
		public static void Look()
		{
			HashSet<string> missing = new HashSet<string>();
			foreach (string[] names in pictures.Values)
			{
				if (names[0] == null) continue;
				if (!Has(tabs, names[0])) missing.Add(names[0]);
				if (!Has(tabs, Unlit(names[0]))) missing.Add(Unlit(names[0]));
			}
			if (missing.Count > 0) foreach (Texture2D texture in Resources.FindObjectsOfTypeAll<Texture2D>()) if (missing.Contains(texture.name)) tabs[texture.name] = texture;
			missing.Clear();
			foreach (string name in wanted) if (!Has(tools, name)) missing.Add(name);
			if (missing.Count > 0) foreach (Sprite sprite in Resources.FindObjectsOfTypeAll<Sprite>()) if (missing.Contains(sprite.name)) tools[sprite.name] = sprite;
		}

		static bool Has<T>(Dictionary<string, T> known, string name) where T : Object
		{
			T found = null;
			return name != null && known.TryGetValue(name, out found) && found != null;
		}

		static string Unlit(string name) { return name.Replace("_selected", ""); }

		// On a tab that isn't chosen, the hangar shows a dark version. "tint" makes one out of the white pictures.
		public static Texture2D Tab(string category, bool isChosen, out Color tint)
		{
			tint = new Color(1, 1, 1, isChosen ? 1 : 0.7f);
			string[] names;
			if (!pictures.TryGetValue(category, out names)) return null;
			if (names[0] != null && names[0] != Unlit(names[0]) && Has(tabs, names[0]) && Has(tabs, Unlit(names[0]))) return tabs[isChosen ? names[0] : Unlit(names[0])];
			if (!isChosen) tint = new Color(0, 0, 0, 0.7f);
			if (names[0] != null && Has(tabs, names[0])) return tabs[names[0]];
			if (names[1] != null) return Spare(names[1]);
			tint = Color.white;
			return HighLogic.CurrentGame == null ? null : GameDatabase.Instance.GetTexture(HighLogic.CurrentGame.flagURL, false);
		}

		public static Texture2D Bulb { get { return Spare("R&D_node_icon_sciencetech"); } }

		static Texture2D Spare(string name) { return GameDatabase.Instance.GetTexture("Squad/PartList/SimpleIcons/" + name, false); }

		public static Sprite Tool(string name)
		{
			if (Has(tools, name)) return tools[name];
			return name == "EditorButtons_MirrorSymmetry_stateMap_1" ? Drawn(ref mirrorOn, true) : name == "EditorButtons_MirrorSymmetry_stateMap_0" ? Drawn(ref mirrorOff, false) : null;
		}

		static Sprite mirrorOn, mirrorOff;

		// There's nothing like the sign for mirroring in flight, so that one gets drawn: one square, or one on both sides of a line
		static Sprite Drawn(ref Sprite known, bool isOn)
		{
			if (known != null) return known;
			const int Size = 128;
			Texture2D texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { name = "InteriorBuilder mirror sign", wrapMode = TextureWrapMode.Clamp };
			Color32[] dots = new Color32[Size * Size];
			for (int y = 0; y < Size; ++y)
				for (int x = 0; x < Size; ++x)
				{
					float a = Mathf.Abs(x + 0.5f - Size / 2), b = Mathf.Abs(y + 0.5f - Size / 2);
					float edge = isOn ? Mathf.Max(Mathf.Abs(a - 20) - 10, b - 13) : Mathf.Max(a, b) - 14;
					if (isOn) edge = Mathf.Min(edge, Mathf.Max(a - 2, b - 26));
					dots[y * Size + x] = new Color32(255, 216, 0, (byte)(255 * Mathf.Clamp01(0.5f - edge)));
				}
			texture.SetPixels32(dots);
			texture.Apply();
			return known = Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f));
		}
	}
}
