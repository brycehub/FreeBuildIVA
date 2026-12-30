using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Settings.cfg, in the mod's folder
	public static class Settings
	{
		public static bool SeatsSetCrewCapacity = true;
		public static bool GravityInHangar = true;
		public static float FlySpeed = 1.6f;
		public static float SnapStep = 0.05f;
		public static float TurnStep = 15;
		public static KeyCode OpenKey = KeyCode.B;
		public static bool HoldToLook = false;
		public static KeyCode MouseKey = KeyCode.Tab;
		public static string NotEquipment = "Akita.Bed, Akita.Cab, Akita.Base, Ranger.MountPoint, noseConeAdapter, roverBody*, KAL9000";
		public static string Quiet = "KerbalEngineer, EditorExtensionsRedux";

		static bool isLoaded, wallRemoval;

		static readonly List<HashSet<string>> wallGroups = new List<HashSet<string>>(); // the parts that go together well enough

		// Whether the wall between these two can come out. Ships remember "no wall" where it can't, and are shown with just the door gone.
		public static bool MayRemoveWall(Part a, Part b)
		{
			Load();
			if (wallRemoval) return true;
			if (a == null || b == null || a.partInfo == null || b.partInfo == null) return false;
			foreach (HashSet<string> group in wallGroups) if (group.Contains(a.partInfo.name) && group.Contains(b.partInfo.name)) return true;
			return false;
		}

		public static void Load()
		{
			if (isLoaded || GameDatabase.Instance == null) return;
			ConfigNode[] nodes = GameDatabase.Instance.GetConfigNodes("FREEBUILDIVA");
			if (nodes.Length == 0) return;
			isLoaded = true;
			ConfigNode node = nodes[0];
			bool removeWalls = false; // to have them all come out by itself, they have to be able to
			node.TryGetValue("wallRemoval", ref wallRemoval);
			node.TryGetValue("removeWalls", ref removeWalls);
			wallRemoval |= removeWalls;
			foreach (string line in node.GetValues("wallRemovalBetween"))
			{
				HashSet<string> group = new HashSet<string>();
				foreach (string name in line.Split(',')) if (name.Trim() != "") group.Add(name.Trim().Replace('_', '.')); // the game does that to part names too
				wallGroups.Add(group);
			}
			node.TryGetValue("seatsSetCrewCapacity", ref SeatsSetCrewCapacity);
			node.TryGetValue("gravityInHangar", ref GravityInHangar);
			node.TryGetValue("flySpeed", ref FlySpeed);
			node.TryGetValue("snapStep", ref SnapStep);
			node.TryGetValue("turnStep", ref TurnStep);
			node.TryGetValue("holdToLook", ref HoldToLook);
			node.TryGetValue("quiet", ref Quiet);
			node.TryGetValue("notEquipment", ref NotEquipment);
			node.TryGetEnum("openKey", ref OpenKey, KeyCode.B);
			node.TryGetEnum("mouseKey", ref MouseKey, KeyCode.Tab);
			FlySpeed = Mathf.Clamp(FlySpeed, 0.2f, 20);
			SnapStep = Mathf.Clamp(SnapStep, 0.005f, 1);
			TurnStep = Mathf.Clamp(TurnStep, 1, 90);
		}
	}
}
