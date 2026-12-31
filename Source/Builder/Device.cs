using System;
using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Something in a cabin that works: a battery, a tank, life support, a freezer. What stands in the cabin is only its looks.
	// The real part hangs on the cabin in that same spot, out of sight, so it costs, weighs and works like any other part.
	public class Device
	{
		public const string Prefix = "device:";

		public string Id; // the real part knows it too
		public string PartName;
		public double Done = 1; // how much of it is built. In the hangar that's always all of it.
		public double Free; // how much of it came for free (see Cheats), so that taking it apart doesn't give anything back for that
		public Part Real;

		public bool IsBuilt { get { return Done >= 1; } }
		public double Paid { get { return Lamp.IsSwitch(this) ? 0 : Math.Max(0, Done - Free); } }
		public AvailablePart Info { get { return PartLoader.getPartInfoByName(PartName); } }

		public Device Copy() { return new Device { Id = Id, PartName = PartName, Done = Done, Free = Free }; }

		public static bool Is(string source) { return source != null && source.StartsWith(Prefix, StringComparison.Ordinal); }

		public static Device For(string source, bool isBuilt) { return Is(source) || Lamp.IsLamp(source) ? new Device { Id = NewId(), PartName = Is(source) ? source.Substring(Prefix.Length) : Lamp.SwitchPart, Done = isBuilt ? 1 : 0 } : null; }

		public static string NewId() { return Guid.NewGuid().ToString("N").Substring(0, 12); }
	}

	// What it takes to build things away from home, the way Extraplanetary Launchpads does it: material by weight, and work
	// by weight, done by the engineers aboard.
	public static class Building
	{
		public struct Material
		{
			public PartResourceDefinition Resource;
			public double Share; // of the weight
			public double Hours; // of work for a ton
		}

		static List<Material> recipe;

		public static List<Material> Recipe { get { return recipe ?? (recipe = ReadRecipe()); } }

		static List<Material> ReadRecipe()
		{
			// what the installed mods build ships from: kits with MKS, rocket parts with only the launchpads
			Dictionary<string, double> shares = new Dictionary<string, double>();
			foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("EL_DefaultStructureRecipe")) Collect(node, shares);
			if (shares.Count == 0 && PartResourceLibrary.Instance.GetDefinition("MaterialKits") != null)
			{
				shares["MaterialKits"] = 0.8;
				shares["SpecializedParts"] = 0.2;
			}
			if (shares.Count == 0) shares["RocketParts"] = 1;

			Dictionary<string, double> rates = new Dictionary<string, double>();
			foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("EL_ResourceRates")) Collect(node, rates);
			double usual, sum = 0;
			if (!rates.TryGetValue("default", out usual)) usual = 5;
			List<Material> all = new List<Material>();
			foreach (KeyValuePair<string, double> share in shares)
			{
				PartResourceDefinition resource = PartResourceLibrary.Instance.GetDefinition(share.Key);
				if (resource == null || resource.density <= 0) continue;
				double hours;
				all.Add(new Material { Resource = resource, Share = share.Value, Hours = rates.TryGetValue(share.Key, out hours) ? hours : usual });
				sum += share.Value;
			}
			for (int i = 0; i < all.Count; ++i) { Material one = all[i]; one.Share /= sum; all[i] = one; }
			return all;
		}

		static void Collect(ConfigNode node, Dictionary<string, double> into)
		{
			foreach (ConfigNode.Value value in node.values)
			{
				double number;
				if (double.TryParse(value.value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out number) && number > 0) into[value.name] = number;
			}
		}

		// Tons, empty
		public static double WeightOf(AvailablePart info) { return Math.Max(0.001, info.partPrefab.mass); }

		public static double Needed(AvailablePart info, Material material) { return WeightOf(info) * material.Share / material.Resource.density; }

		public static double HoursFor(AvailablePart info)
		{
			double hours = 0;
			foreach (Material material in Recipe) hours += WeightOf(info) * material.Share * material.Hours;
			return hours;
		}

		public static double Aboard(Part part, PartResourceDefinition resource)
		{
			double amount, most;
			part.vessel.GetConnectedResourceTotals(resource.id, out amount, out most);
			return amount;
		}

		public static bool HasEngineer(Vessel vessel)
		{
			foreach (ProtoCrewMember crew in vessel.GetVesselCrew())
			{
				if (crew.trait == KerbalRoster.engineerTrait || crew.HasEffect("RepairSkill")) return true;
			}
			return false;
		}

		// Hours of work done in an hour, by everyone aboard together
		public static double Productivity(Vessel vessel)
		{
			double sum = 0;
			bool hasWorkshops = false;
			foreach (Part part in vessel.parts)
			{
				foreach (PartModule module in part.Modules)
				{
					if (module.moduleName != "ELWorkshop") continue;
					hasWorkshops = true;
					double own;
					if (Workshop.Ask(module, out own)) sum += own;
				}
			}
			if (hasWorkshops || Workshop.IsInstalled) return Math.Max(0, sum);
			foreach (ProtoCrewMember crew in vessel.GetVesselCrew()) if (crew.trait == KerbalRoster.engineerTrait || crew.HasEffect("RepairSkill")) sum += 0.2 * (1 + crew.experienceLevel);
			return sum;
		}

		// Why nothing gets built right now, or null
		public static string Problem(Vessel vessel)
		{
			if (!HasEngineer(vessel)) return "It takes an engineer aboard to build that";
			if (Productivity(vessel) <= 0) return "Your engineer has nowhere to work: productivity is 0";
			return null;
		}

		static class Workshop
		{
			static System.Reflection.MethodInfo update;
			static System.Reflection.PropertyInfo productivity, active;
			static bool? isInstalled;

			public static bool IsInstalled
			{
				get
				{
					if (isInstalled == null) isInstalled = AssemblyLoader.GetClassByName(typeof(PartModule), "ELWorkshop") != null;
					return isInstalled.Value;
				}
			}

			public static bool Ask(PartModule module, out double own)
			{
				own = 0;
				if (update == null || update.DeclaringType != module.GetType())
				{
					update = module.GetType().GetMethod("UpdateProductivity", Type.EmptyTypes);
					productivity = module.GetType().GetProperty("Productivity");
					active = module.GetType().GetProperty("isActive");
					if (update == null || productivity == null) return false;
				}
				if (active != null && !(bool)active.GetValue(module, null)) return false;
				update.Invoke(module, null);
				own = (double)productivity.GetValue(module, null);
				return true;
			}
		}
	}
}
