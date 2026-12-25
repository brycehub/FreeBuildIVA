using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FreeBuildIVA.Builder
{
	// Whether the player is writing in some text box, so that keys are letters right now.
	// GUIUtility.keyboardControl doesn't tell: windows of other mods hold on to that without anyone typing.
	public static class Typing
	{
		static readonly Func<bool> inOldBox = Find();

		static Func<bool> Find()
		{
			try
			{
				PropertyInfo property = typeof(GUIUtility).GetProperty("textFieldInput", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
				return property == null ? null : (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), property.GetGetMethod(true));
			}
			catch (Exception) { return null; }
		}

		public static bool IsOn
		{
			get
			{
				if (inOldBox != null && inOldBox()) return true;
				GameObject chosen = EventSystem.current == null ? null : EventSystem.current.currentSelectedGameObject;
				if (chosen == null || !chosen.activeInHierarchy) return false;
				InputField field = chosen.GetComponent<InputField>();
				return field != null ? field.isFocused : chosen.GetComponent("TMP_InputField") != null;
			}
		}
	}
}
