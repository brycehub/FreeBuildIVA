using System.Linq;
using FreeIva;

namespace FreeBuildIVA.Builder
{
	// Some parts have no inside of their own but let kerbals through, from one end to the other: adapters and fuel tanks
	// that were switched to Passable, decouplers, tubes. FreeIva joins the cabins on both sides of them, so this does too.
	static class Passage
	{
		// The cabin that a hatch at this attachment point leads to, and the point it arrives at. False if there's none.
		public static bool Find(Part from, string node, out Part cabin, out AttachNode arrival)
		{
			cabin = null;
			arrival = null;
			if (from == null || string.IsNullOrEmpty(node)) return false;
			AttachNode way = from.FindAttachNode(node);
			Part last = from;
			for (int i = 0; i < 100 && way != null && way.attachedPart != null; ++i)
			{
				Part next = way.attachedPart;
				AttachNode back = next.FindAttachNodeByPart(last);
				if (back == null) return false; // attached to its side
				ModuleInteriorLayout inside = ModuleInteriorLayout.On(next);
				if (inside != null && inside.InteriorName != null)
				{
					cabin = next;
					arrival = back;
					return true;
				}
				string far = FarEnd(next, back.id);
				if (far == null) return false;
				way = next.FindAttachNode(far);
				last = next;
			}
			return false;
		}

		// The flexible docking port that a hatch at this attachment point leads to, or null. It has a tunnel instead of a cabin.
		public static Part PortAt(Part from, string node)
		{
			AttachNode way = from == null || string.IsNullOrEmpty(node) ? null : from.FindAttachNode(node);
			Part last = from;
			for (int i = 0; i < 100 && way != null && way.attachedPart != null; ++i)
			{
				Part next = way.attachedPart;
				AttachNode back = next.FindAttachNodeByPart(last);
				if (back == null) return null;
				if (FlexTunnel.IsPort(next)) return back.id == "bottom" ? next : null;
				ModuleInteriorLayout inside = ModuleInteriorLayout.On(next);
				if (inside != null && inside.InteriorName != null) return null;
				string far = FarEnd(next, back.id);
				if (far == null) return null;
				way = next.FindAttachNode(far);
				last = next;
			}
			return null;
		}

		// A part that's in the way, but would let kerbals through to another cabin if it were switched to Passable. Fuel tanks
		// come blocked, because a passage takes up part of the tank.
		public static Part Blocker(Part from, string node)
		{
			AttachNode way = from == null || string.IsNullOrEmpty(node) ? null : from.FindAttachNode(node);
			Part last = from;
			for (int i = 0; i < 100 && way != null && way.attachedPart != null; ++i)
			{
				Part next = way.attachedPart;
				AttachNode back = next.FindAttachNodeByPart(last);
				ModuleInteriorLayout inside = ModuleInteriorLayout.On(next);
				if (back == null || (inside != null && inside.InteriorName != null)) return null;
				string far = FarEnd(next, back.id);
				if (far == null) return CanSwitch(next) && LeadsToCabin(next, back) ? next : null;
				way = next.FindAttachNode(far);
				last = next;
			}
			return null;
		}

		static bool CanSwitch(Part part)
		{
			ModuleFreeIva module = part.Modules.OfType<ModuleFreeIva>().FirstOrDefault();
			return module != null && module.passThroughNodeA == "" && module.passThroughNodeB == "" && module.partInfo != "" && part.Modules.Contains("ModuleB9PartSwitch");
		}

		static bool LeadsToCabin(Part part, AttachNode back)
		{
			foreach (AttachNode node in part.attachNodes)
			{
				if (node == back || node.attachedPart == null) continue;
				Part cabin;
				AttachNode arrival;
				ModuleInteriorLayout inside = ModuleInteriorLayout.On(node.attachedPart);
				if (inside != null && inside.InteriorName != null) return true;
				if (Find(part, node.id, out cabin, out arrival) || Blocker(part, node.id) != null) return true;
			}
			return false;
		}

		static string FarEnd(Part part, string node)
		{
			ModuleFreeIva module = part.Modules.OfType<ModuleFreeIva>().FirstOrDefault();
			if (module == null) return null;
			string far = node == module.passThroughNodeA ? module.passThroughNodeB : node == module.passThroughNodeB ? module.passThroughNodeA : null;
			return string.IsNullOrEmpty(far) ? null : far;
		}
	}
}
