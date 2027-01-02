using System;
using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Which of the installed parts can do their work inside a cabin
	public static class DeviceParts
	{
		public const string Battery = "Battery", Power = "Power", Tank = "Tank", LifeSupport = "Life support", Freezer = "Freezer", Storage = "Storage", Control = "Control", Science = "Science", Workshop = "Workshop", Light = "Light";
		static readonly string[] order = { Battery, Power, Tank, LifeSupport, Freezer, Workshop, Storage, Science, Control, Light };

		const float Longest = 2, Widest = 1.4f; // metres

		// Names of part modules, or the start of them. The first one found says what kind of thing it is.
		static readonly string[,] abilities =
		{
			{ "DeepFreezer", Freezer }, { "USILS_", LifeSupport }, { "ModuleLifeSupport", LifeSupport }, { "ModuleHabitation", LifeSupport }, { "USI_SwappableBay", LifeSupport }, { "USI_Converter", LifeSupport },
			{ "DischargeCapacitor", Battery }, { "ModuleGenerator", Power }, { "FissionGenerator", Power }, { "ModuleRadioisotopeGenerator", Power }, { "WBIModulePowerUnitConverter", Power }, { "ModuleResourceConverter", Power }, { "ModuleKPBSConverter", Power }, { "ModuleSystemHeatConverter", Power }, { "ModuleSystemHeatFissionReactor", Power },
			{ "ELWorkshop", Workshop }, { "ELConverter", Workshop }, { "ModuleScienceLab", Science }, { "ModuleScienceContainer", Science },
			{ "ModuleCommand", Control }, { "kOSProcessor", Control }, { "ModuleReactionWheel", Control }, { "ModuleInventoryPart", Storage }, { "ModuleKISInventory", Storage },
			{ "ModuleLight", Light }
		};

		// These have to be outside, or are the ship itself
		static readonly string[] outside =
		{
			"Engine", "ModuleRCS", "Wheel", "Parachute", "Parafoil", "SolarPanel", "ControlSurface", "LiftingSurface", "AeroSurface", "DeployableAero", "DockingNode", "WeldablePort", "Decouple", "LaunchClamp", "ResourceIntake",
			"Radiator", "DeployableAntenna", "Harvester", "Drill", "Asteroid", "Comet", "GrappleNode", "MagneticNode", "Robotic", "ProceduralFairing", "CargoBay", "Ablator", "AdjustableLeg", "LevelingBase", "Ladder", "GroundPart", "GroundExp", "GroundScience",
			"GroundComms", "KASLink", "KASJoint", "KerbalSeat", "Firework", "KerBalloon", "Alternator", "WingProcedural", "HeatPump", "PETTurbine", "Wearable", "KISItem", "WOLF_", "PowerCoupler", "Demolition", "SupplyLine", "Sentinel", "Jettison", "Exchanger", "ELTarget", "CModule"
		};

		static readonly HashSet<string> notStored = new HashSet<string> { "SolidFuel", "Ablator", "EVA Propellant", "IntakeAir", "IntakeAtm", "StoredCharge" };

		static readonly Dictionary<string, Entry> all = new Dictionary<string, Entry>();

		public static IEnumerable<Entry> Entries { get { return all.Values; } }
		public static bool IsOne(string part) { return all.ContainsKey(part); }
		public static int Rank(Entry entry) { return Array.IndexOf(order, entry.Kind); }

		// Every part of this sort gets a module that knows whether it's in a cabin. It has to be on the blueprint for the game to
		// remember it in saved ships, so this happens once, as soon as all parts are known.
		public static void Prepare()
		{
			Settings.Load();
			all.Clear();
			Borrowed.Prepare();
			Lamp.Prepare();
			foreach (AvailablePart info in PartLoader.LoadedPartsList)
			{
				try
				{
					string kind = KindOf(info);
					if (kind == null) continue;
					Bounds bounds;
					if (!ShipParts.Measure(info, out bounds)) continue;
					float[] sides = { bounds.size.x, bounds.size.y, bounds.size.z };
					Array.Sort(sides);
					if (!IsOurs(info) && (sides[2] > Longest || sides[1] > Widest) || sides[2] < ShipParts.Smallest) continue; // (the big gardens are for domes)
					Entry entry = ShipParts.Describe(info, bounds, Device.Prefix, Catalog.Equipment);
					entry.Kind = kind;
					if (kind == Light) entry.Category = Catalog.Lights;
					if (IsFloorKind(info)) entry.Sticks = false; // it stands upright, also with its back to a wall
					entry.GoesBeside = IsOurs(info) && entry.Sticks && entry.Up.y > 0.5f;
					BoxCollider box = entry.GoesBeside ? info.partPrefab.GetComponentInChildren<BoxCollider>(true) : null;
					if (box != null) // leaves may hang over the edge, a row still has to be flush
					{
						entry.Bounds.min = new Vector3(-box.size.x / 2, entry.Bounds.min.y, -box.size.z / 2);
						entry.Bounds.max = new Vector3(box.size.x / 2, entry.Bounds.max.y, box.size.z / 2);
					}
					if (info.partPrefab.FindModuleImplementing<ModuleCabinDevice>() == null) info.partPrefab.AddModule("ModuleCabinDevice", true);
					all[info.name] = entry;
				}
				catch (Exception error) { Debug.LogWarning("[FreeBuildIVA] skipped " + info.name + " for the equipment list: " + error.Message); }
			}
			Debug.Log("[FreeBuildIVA] " + all.Count + " parts work inside a cabin");
		}

		// Made for cabins (Equipment.cfg), without a side that goes on walls. The game makes one up for those.
		static bool IsFloorKind(AvailablePart info) { return IsOurs(info) && info.partConfig != null && !info.partConfig.HasValue("node_attach"); }

		public static bool IsOurs(AvailablePart info) { return info.name.StartsWith("fbi", StringComparison.Ordinal); }

		static bool IsUnwanted(string name)
		{
			foreach (string word in Settings.NotEquipment.Split(','))
			{
				string part = word.Trim();
				if (part.Length > 0 && (part.EndsWith("*", StringComparison.Ordinal) ? name.StartsWith(part.Substring(0, part.Length - 1), StringComparison.OrdinalIgnoreCase) : string.Equals(name, part, StringComparison.OrdinalIgnoreCase))) return true;
			}
			return false;
		}

		static string KindOf(AvailablePart info)
		{
			Part prefab = info.partPrefab;
			if (prefab == null || info.TechHidden || info.TechRequired == "Unresearchable" || info.category == PartCategories.Structural || info.category == PartCategories.Aero) return null;
			bool isMadeForCabins = prefab.FindModuleImplementing<ModuleCabinDevice>() != null; // see Equipment.cfg
			// without a category it's either an old part that's only there for old ships, or one that another mod sorts by its tags
			if (!isMadeForCabins && info.category == PartCategories.none && (info.tags == null || info.tags.IndexOf("cck", StringComparison.OrdinalIgnoreCase) < 0)) return null;
			if (info.name.StartsWith("kerbalEVA", StringComparison.Ordinal) || IsUnwanted(info.name) || prefab is CompoundPart || info.name == Lamp.SwitchPart) return null;

			string kind = null;
			int best = int.MaxValue;
			foreach (PartModule module in prefab.Modules)
			{
				string name = module.moduleName;
				if (string.IsNullOrEmpty(name)) continue;
				foreach (string word in outside) if (name.IndexOf(word, StringComparison.Ordinal) >= 0) return null;
				for (int i = 0; i < abilities.GetLength(0); ++i)
				{
					if (i >= best || !name.StartsWith(abilities[i, 0], StringComparison.Ordinal)) continue;
					best = i;
					kind = abilities[i, 1];
				}
			}
			if (prefab.CrewCapacity > 0 && kind != Freezer) return null; // that's a cabin

			bool hasCharge = false, hasOther = false;
			foreach (PartResource resource in prefab.Resources)
			{
				if (resource.maxAmount <= 0 || notStored.Contains(resource.resourceName)) continue;
				if (resource.resourceName == "ElectricCharge") hasCharge = true; else hasOther = true;
			}
			ModuleCabinDevice device = prefab.FindModuleImplementing<ModuleCabinDevice>();
			if (device != null && device.workers > 0) return Workshop; // whatever else it can do
			if (kind == null || kind == Storage) kind = hasOther ? Tank : kind ?? (hasCharge ? Battery : null);
			return kind ?? (isMadeForCabins ? LifeSupport : null);
		}

		// What it holds and what it does, in a few words
		public static string Summary(AvailablePart info)
		{
			List<string> words = new List<string>();
			foreach (PartResource resource in info.partPrefab.Resources)
			{
				if (resource.maxAmount > 0 && !notStored.Contains(resource.resourceName)) words.Add(Amount(resource.maxAmount) + " " + resource.info.displayName);
			}
			return string.Join(", ", words.ToArray());
		}

		public static string Amount(double amount) { return amount >= 100 ? amount.ToString("#,0") : amount >= 10 ? amount.ToString("0.#") : amount.ToString("0.##"); }

		// In a career you can only use what you've researched
		public static bool IsAvailable(AvailablePart info)
		{
			if (info == null) return false;
			if (HighLogic.CurrentGame == null || HighLogic.CurrentGame.Mode == Game.Modes.SANDBOX || ResearchAndDevelopment.Instance == null) return true;
			return ResearchAndDevelopment.PartTechAvailable(info) && ResearchAndDevelopment.PartModelPurchased(info);
		}
	}
}
