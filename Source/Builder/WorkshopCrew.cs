using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace FreeBuildIVA.Builder
{
	// Extraplanetary Launchpads builds faster the more kerbals sit in its workshops. A workshop desk has no seats, so its
	// workers come from the cabin it stands in: the best ones first, one to a desk. Whoever works at a desk doesn't
	// count for the cabin's own workshop as well, because nobody can work in two places at once.
	// Works without Launchpads installed: then none of this is switched on.
	[HarmonyPatch]
	static class WorkshopCrew
	{
		const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
		const string Name = "ELWorkshop";

		static MethodInfo update, moved, worth, tellNet;
		static FieldInfo factor, alone, total, skilled, unskilled;
		static PropertyInfo net;

		static bool Prepare()
		{
			if (update != null) return true;
			Type type = null;
			foreach (AssemblyLoader.LoadedAssembly loaded in AssemblyLoader.loadedAssemblies)
			{
				type = loaded.assembly.GetType("ExtraplanetaryLaunchpads.ELWorkshop", false);
				if (type != null) break;
			}
			if (type == null) return false;
			moved = type.GetMethod("onCrewTransferred", Any);
			worth = type.GetMethod("KerbalContribution", Any);
			factor = type.GetField("ProductivityFactor", Any);
			alone = type.GetField("UnmannedProductivity", Any);
			total = type.GetField("_Productivity", Any);
			skilled = type.GetField("enableSkilled", Any);
			unskilled = type.GetField("enableUnskilled", Any);
			net = type.GetProperty("workNet", Any);
			tellNet = net == null ? null : net.PropertyType.GetMethod("ForceProductivityUpdate", Any);
			MethodInfo found = type.GetMethod("UpdateProductivity", Any);
			if (found == null || moved == null || worth == null || factor == null || alone == null || total == null || skilled == null || unskilled == null || tellNet == null)
			{
				UnityEngine.Debug.LogWarning("[FreeBuildIVA] this version of Extraplanetary Launchpads works differently, nobody can work at the workshop desks");
				return false;
			}
			update = found;
			return true;
		}

		static MethodBase TargetMethod() { return update; }

		static PartModule WorkshopOf(Part part) { return part == null || !part.Modules.Contains(Name) ? null : part.Modules[Name]; }

		static bool IsDesk(Part part)
		{
			ModuleCabinDevice device = ModuleCabinDevice.On(part);
			return device != null && device.workers > 0 && device.IsInside && part.parent != null && WorkshopOf(part) != null;
		}

		static List<Part> DesksIn(Part cabin)
		{
			List<Part> desks = new List<Part>();
			foreach (Part child in cabin.children) if (IsDesk(child)) desks.Add(child);
			return desks;
		}

		// Launchpads looks at who's there, to see whether they can teach the others
		static void Prefix(PartModule __instance, out List<ProtoCrewMember> __state)
		{
			__state = null;
			Part part = __instance.part;
			if (!IsDesk(part)) return;
			__state = part.protoModuleCrew;
			part.protoModuleCrew = part.parent.protoModuleCrew;
		}

		static void Finalizer(PartModule __instance, List<ProtoCrewMember> __state)
		{
			if (__state != null) __instance.part.protoModuleCrew = __state;
		}

		struct Worker { public ProtoCrewMember Crew; public double Worth; }

		static double Worth(PartModule workshop, ProtoCrewMember crew) { return (double)worth.Invoke(workshop, new object[] { crew }); }
		static float Factor(PartModule workshop) { return (float)factor.GetValue(workshop); }

		static void Postfix(PartModule __instance)
		{
			Part part = __instance.part;
			if (part == null) return;
			bool isDesk = IsDesk(part);
			Part cabin = isDesk ? part.parent : part;
			List<Part> desks = DesksIn(cabin);
			if (desks.Count == 0) return;

			PartModule judge = WorkshopOf(desks[0]), own = WorkshopOf(cabin);
			skilled.SetValue(judge, skilled.GetValue(__instance)); // the same people, so the same answer
			unskilled.SetValue(judge, unskilled.GetValue(__instance));
			List<Worker> waiting = new List<Worker>();
			foreach (ProtoCrewMember crew in cabin.protoModuleCrew)
			{
				Worker worker = new Worker { Crew = crew, Worth = Worth(judge, crew) };
				int at = waiting.Count; // the best one first, and who came first if they're as good
				while (at > 0 && waiting[at - 1].Worth < worker.Worth) --at;
				waiting.Insert(at, worker);
			}
			waiting.RemoveAll(worker => worker.Worth <= 0); // they'd only get in the way

			float ownFactor = own == null ? 0 : Factor(own);
			HashSet<ProtoCrewMember> busy = new HashSet<ProtoCrewMember>();
			double sum = 0;
			string names = "";
			foreach (Part desk in desks)
			{
				PartModule workshop = WorkshopOf(desk);
				if (Factor(workshop) <= ownFactor) continue; // the cabin itself is at least as good
				for (int i = ModuleCabinDevice.On(desk).workers; i > 0 && busy.Count < waiting.Count; --i)
				{
					ProtoCrewMember crew = waiting[busy.Count].Crew;
					busy.Add(crew);
					if (desk != part) continue;
					sum += Worth(__instance, crew);
					names += (names.Length > 0 ? ", " : "") + crew.name;
				}
			}
			if (isDesk) ModuleCabinDevice.On(part).atWork = names.Length > 0 ? names : cabin.protoModuleCrew.Count == 0 ? "nobody in this cabin" : Factor(__instance) <= ownFactor ? "this cabin is a workshop itself" : "nobody free who can do this";
			else foreach (ProtoCrewMember crew in cabin.protoModuleCrew) if (!busy.Contains(crew)) sum += Worth(__instance, crew);
			total.SetValue(__instance, sum * Factor(__instance) + (float)alone.GetValue(__instance));
		}

		// Someone came in or left. Launchpads itself only notices that for its own seats, and after a while.
		[HarmonyPatch]
		static class Moved
		{
			static bool Prepare() { return WorkshopCrew.Prepare(); }
			static MethodBase TargetMethod() { return moved; }

			static void Postfix(PartModule __instance, GameEvents.HostedFromToAction<ProtoCrewMember, Part> hft)
			{
				Part part = __instance.part;
				if (!IsDesk(part) || (hft.from != part.parent && hft.to != part.parent)) return;
				object now = net.GetValue(__instance, null);
				if (now as UnityEngine.Object != null) tellNet.Invoke(now, null);
			}
		}
	}
}
