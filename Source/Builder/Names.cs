using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Turns names like "NF_HAB_Table_Round" into "Table Round"
	public static class Names
	{
		static readonly string[] prefixes = { "NF_RPM_CNSL_", "NF_ASET_", "NF_CNSL_", "NF_COMP_", "NF_CRGO_", "NF_FOOD_", "NF_GYM_", "NF_HAB_", "NF_LABL_", "NF_LGHT_", "NF_PAPR_", "NF_PLNT_", "NF_RACK_", "NF_RAIL_", "NF_SCI_", "NF_SCRN_", "NF_SEAT_", "NF_", "RS_LGHT_", "RS_", "htProps_", "MAS_ASET_", "MAS_JSI_", "MAS_", "MAS.", "ASET_", "JSIAA_", "JSI", "wbi", "FreeIva_", "SSPX_", "sspx-", "EL_", "OPT_", "opt_iva_", "Squad/Props/PropsGeneric/" };

		static readonly Dictionary<string, string> kinds = new Dictionary<string, string>
		{
			{ "NF_RAIL_Ladder", "Ladder" }, { "NF_RAIL_", "Handrail " }, { "NF_LABL_", "Sign " }, { "NF_RACK_", "Rack " }, { "NF_LGHT_", "Light " }, { "NF_SEAT_Chair_", "Chair " }, { "NF_SEAT_", "Seat " },
			{ "NF_SCRN_", "Screen " }, { "NF_CNSL_", "Console " }, { "NF_CAMERA_", "Camera " }, { "NF_PAPR_PostIt_", "Post-it " }
		};

		public static string Pretty(string name)
		{
			string rest = name.Replace("(Clone)", "").Trim();
			int copy = rest.LastIndexOf(" (", StringComparison.Ordinal); // "Hammock (1)" is a hammock
			if (copy > 0 && rest.EndsWith(")", StringComparison.Ordinal)) rest = rest.Substring(0, copy);
			int slash = rest.LastIndexOf('/');
			if (slash >= 0 && slash < rest.Length - 1) rest = rest.Substring(slash + 1);
			foreach (KeyValuePair<string, string> pair in kinds)
			{
				if (rest.StartsWith(pair.Key, StringComparison.Ordinal)) { rest = pair.Value + rest.Substring(pair.Key.Length); break; }
			}
			foreach (string prefix in prefixes)
			{
				if (rest.Length > prefix.Length + 1 && rest.StartsWith(prefix, StringComparison.Ordinal)) { rest = rest.Substring(prefix.Length); break; }
			}

			StringBuilder words = new StringBuilder();
			for (int i = 0; i < rest.Length; ++i)
			{
				char c = rest[i];
				if (c == '_' || c == '-' || c == '.' || c == ' ') { if (words.Length > 0 && words[words.Length - 1] != ' ') words.Append(' '); continue; }
				bool newWord = i > 0 && words.Length > 0 && words[words.Length - 1] != ' '
					&& ((char.IsUpper(c) && (char.IsLower(rest[i - 1]) || (i + 1 < rest.Length && char.IsLower(rest[i + 1]) && char.IsUpper(rest[i - 1]))))
					|| (char.IsDigit(c) && char.IsLetter(rest[i - 1]) && rest.Length > 4 && !(rest[i - 1] == 'x' && i > 1 && char.IsDigit(rest[i - 2]))));
				if (newWord) words.Append(' ');
				words.Append(c);
			}
			// "Seat Left 001" is just "Seat Left"
			string text = words.ToString().Trim();
			int last = text.LastIndexOf(' ');
			if (last > 0 && text.Length - last - 1 >= 3)
			{
				bool isNumber = true;
				for (int i = last + 1; i < text.Length; ++i) isNumber &= char.IsDigit(text[i]);
				if (isNumber) text = text.Substring(0, last);
			}
			if (text.Length == 0) text = name;
			return char.ToUpperInvariant(text[0]) + text.Substring(1);
		}

		public static string OfPiece(Vector3 size)
		{
			float longest = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
			return longest > 0.6f ? "Built-in furniture" : longest > 0.2f ? "Built-in object" : "Built-in detail";
		}

		public static string OfSource(string source)
		{
			int colon = source.IndexOf(':');
			if (colon < 0) return source;
			string rest = source.Substring(colon + 1);
			if (Structure.Is(source)) return Structure.EntryFor(source).Name;
			if (source.StartsWith("part:", StringComparison.Ordinal) || Device.Is(source))
			{
				AvailablePart part = PartLoader.getPartInfoByName(rest);
				return part == null ? rest : part.title;
			}
			if (source.StartsWith("prop:", StringComparison.Ordinal)) return Pretty(rest);
			string[] parts = rest.Split('|');
			return source.StartsWith("piece:", StringComparison.Ordinal) ? "Built-in object" : parts.Length > 1 ? Pretty(parts[1]) : Pretty(rest);
		}
	}
}
