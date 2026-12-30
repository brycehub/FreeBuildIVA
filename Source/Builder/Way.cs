using System;
using FreeIva;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// A doorway between two cabins. It starts with its wall and its door, and the player can take out either.
	public class Way
	{
		public const int Closed = 0, NoDoor = 1, NoWall = 2;
		public static readonly string[] StateNames = { "Closed", "NoDoor", "NoWall" };

		public Room A, B;
		public Room.HatchInfo HatchA, HatchB;
		public bool IsAjar; // opened for a moment, not taken out
		public int Usual; // if the player never decided
		public bool IsDoorAtA = true; // which side has the door right now

		public Room Other(Room room) { return room == A ? B : A; }
		public Room.HatchInfo At(Room room) { return room == A ? HatchA : HatchB; }

		public int State
		{
			get
			{
				int state = Between(A.Ways, HatchA.Key, B.Ways, HatchB.Key);
				if (state < 0) state = Usual;
				return state == NoWall && !CanLoseWall ? NoDoor : state;
			}
			set
			{
				if (value < 0) { A.Ways.Remove(HatchA.Key); B.Ways.Remove(HatchB.Key); return; } // never decided
				A.Ways[HatchA.Key] = value;
				B.Ways[HatchB.Key] = value;
			}
		}

		public bool CanLoseWall { get { return Settings.MayRemoveWall(A.Part, B.Part); } }

		// What the player chose, or -1 if they never did. Also "no wall" where the settings don't allow it, so it isn't lost.
		public int Choice { get { return Between(A.Ways, HatchA.Key, B.Ways, HatchB.Key); } }

		public bool IsDecided { get { return A.Ways.ContainsKey(HatchA.Key) || B.Ways.ContainsKey(HatchB.Key) || A.Doors.ContainsKey(HatchA.Key) || B.Doors.ContainsKey(HatchB.Key); } }

		// Which side the player wants the door on: 1 for A, 0 for B, -1 if they never said
		public int DoorSide
		{
			get { return Side(A.Doors, HatchA.Key, B.Doors, HatchB.Key); }
			set
			{
				if (value < 0) { A.Doors.Remove(HatchA.Key); B.Doors.Remove(HatchB.Key); return; }
				A.Doors[HatchA.Key] = value == 1;
				B.Doors[HatchB.Key] = value != 1;
			}
		}

		public bool IsDoorIn(Room room) { return IsDoorAtA == (room == A); }

		static int Side(System.Collections.Generic.Dictionary<string, bool> a, string hatchA, System.Collections.Generic.Dictionary<string, bool> b, string hatchB)
		{
			bool first, second;
			if (a == null || b == null || !a.TryGetValue(hatchA, out first) || !b.TryGetValue(hatchB, out second) || first == second) return -1;
			return first ? 1 : 0;
		}

		// Both sides have to agree, so a cabin moved to another place on the ship starts out closed there.
		// -1 if the player hasn't decided anything.
		static int Between(System.Collections.Generic.Dictionary<string, int> a, string hatchA, System.Collections.Generic.Dictionary<string, int> b, string hatchB)
		{
			int first, second;
			bool hasA = a != null && a.TryGetValue(hatchA, out first), hasB = b != null && b.TryGetValue(hatchB, out second);
			if (!hasA && !hasB) return -1;
			if (!hasA || !hasB) return Closed;
			return Mathf.Min(a[hatchA], b[hatchB]);
		}

		// Which way out of this cabin
		public string SideOf(Room room) { return SideOf(room, Outward(room)); }

		public static string SideOf(Room room, Vector3 way)
		{
			float up = Vector3.Dot(way, room.Up), front = Vector3.Dot(way, room.Front), right = Vector3.Dot(way, Vector3.Cross(room.Up, room.Front));
			if (Mathf.Abs(up) > 0.7f) return up > 0 ? "above" : "below";
			if (Mathf.Abs(front) >= Mathf.Abs(right)) return front > 0 ? "front" : "back";
			return right > 0 ? "right" : "left";
		}

		// In the cabin's own space
		public Vector3 Outward(Room room)
		{
			return At(room).Outward(room);
		}

		// ---- what the player chose, for the hatches of a ship in flight ----

		public static int Answer(FreeIvaHatch a, FreeIvaHatch b)
		{
			// a flexible port has nothing to keep it in, so only the cabin knows
			if (FlexTunnel.IsIn(b)) return Alone(a);
			if (FlexTunnel.IsIn(a)) return Alone(b);
			return Between(WaysOf(a), KeyOf(a), WaysOf(b), KeyOf(b));
		}

		static int Alone(FreeIvaHatch hatch)
		{
			System.Collections.Generic.Dictionary<string, int> ways = WaysOf(hatch);
			int state;
			return ways != null && ways.TryGetValue(KeyOf(hatch), out state) ? Mathf.Min(state, NoDoor) : -1;
		}

		static string KeyOf(FreeIvaHatch hatch) { return !string.IsNullOrEmpty(hatch.attachNodeId) ? hatch.attachNodeId : "dock:" + hatch.dockingPortNodeName; }

		public static int AnswerSide(FreeIvaHatch a, FreeIvaHatch b)
		{
			Layout first = LayoutOf(a), second = LayoutOf(b);
			return first == null || second == null ? -1 : Side(first.Doors, KeyOf(a), second.Doors, KeyOf(b));
		}

		static System.Collections.Generic.Dictionary<string, int> WaysOf(FreeIvaHatch hatch)
		{
			Layout layout = LayoutOf(hatch);
			return layout == null ? null : layout.Ways;
		}

		static Layout LayoutOf(FreeIvaHatch hatch)
		{
			ModuleInteriorLayout module = ModuleInteriorLayout.On(hatch.part);
			return module == null || hatch.internalModel == null ? null : module.Find(hatch.internalModel.internalName);
		}
	}
}
