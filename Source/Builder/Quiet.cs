using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Some mods keep drawing on the screen when the game's interface is hidden, right over the builder. And in the hangar some
	// keep listening to the keyboard: Editor Extensions moved the whole ship when a key was pressed in here. The mods named in
	// Settings.cfg wait until the builder closes. Nothing else about them changes.
	static class Quiet
	{
		static readonly HashSet<string> done = new HashSet<string>();

		public static void Hush()
		{
			foreach (string mod in Settings.Quiet.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
			{
				if (!done.Add(mod)) continue;
				foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
				{
					if (assembly.GetName().Name != mod) continue;
					Type[] types;
					try { types = assembly.GetTypes(); }
					catch (ReflectionTypeLoadException error) { types = error.Types; }
					foreach (Type type in types)
					{
						if (type == null || type.ContainsGenericParameters || !typeof(MonoBehaviour).IsAssignableFrom(type)) continue;
						Hold(type, "OnGUI", "MayDraw");
						Hold(type, "Update", "MayListen");
					}
				}
			}
		}

		static void Hold(Type type, string name, string until)
		{
			MethodInfo method = type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
			if (method == null || method.IsAbstract) return;
			try { new Harmony("FreeBuildIVA").Patch(method, new HarmonyMethod(typeof(Quiet).GetMethod(until, BindingFlags.Static | BindingFlags.NonPublic))); }
			catch (Exception error) { Debug.LogWarning("[FreeBuildIVA] can't quiet " + type.FullName + ": " + error.Message); }
		}

		static bool MayDraw() { return Session.Current == null; }
		static bool MayListen() { return Session.Current == null || !HighLogic.LoadedSceneIsEditor; }
	}
}
