using System.Collections.Generic;
using FreeIva;
using HarmonyLib;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Centrifuges have two cabins. The ring spins, and up is wherever the axle is. The core in the middle stands still. The ring
	// is the part's own cabin, the core is one FreeIva puts in with it.
	public static class Ring
	{
		static readonly Dictionary<string, string> cores = new Dictionary<string, string>();

		// The cabin in the middle of this one, or null if this isn't a ring
		public static string CoreOf(InternalModel cabin)
		{
			if (cabin == null) return null;
			foreach (Transform child in cabin.transform) // the game gives every module an object of its own
			{
				InternalModuleFreeIva module = child.GetComponent<InternalModuleFreeIva>();
				if (module != null) return string.IsNullOrEmpty(module.secondaryInternalName) ? null : module.secondaryInternalName;
			}
			return null;
		}

		public static string CoreOf(string interior)
		{
			if (interior == null) return null;
			string core;
			if (!cores.TryGetValue(interior, out core)) cores[interior] = core = CoreOf(PartLoader.GetInternalPart(interior));
			return core;
		}

		public static InternalModel LiveCore(InternalModel cabin)
		{
			InternalModuleFreeIva module = cabin == null ? null : InternalModuleFreeIva.GetForModel(cabin);
			return module == null ? null : module.SecondaryInternalModel;
		}

		// All the cabins of a part that were looked at so far
		public static IEnumerable<Room> RoomsIn(Part part)
		{
			if (part == null || part.internalModel == null) yield break;
			Room room = Room.Of(part.internalModel), core = Room.Of(LiveCore(part.internalModel));
			if (room != null) yield return room;
			if (core != null) yield return core;
		}

		// Where the object of this device stands
		public static Room RoomWith(Part device)
		{
			ModuleCabinDevice module = ModuleCabinDevice.On(device);
			if (module == null) return null;
			foreach (Room room in RoomsIn(device.parent)) foreach (Item item in room.Items) if (item.Device != null && item.Device.Id == module.inside && !item.Gone) return room;
			return null;
		}

		// A folded centrifuge has no cabin yet
		public static bool IsFolded(Part part)
		{
			if (!HighLogic.LoadedSceneIsFlight || part.internalModel != null) return false;
			ModuleFreeIva module = part.FindModuleImplementing<ModuleFreeIva>();
			return module != null && module.Deployable != null && !module.Deployable.IsDeployed;
		}

		static ICentrifuge MotorOf(Room room)
		{
			InternalModuleFreeIva module = room == null || !room.IsRing || !room.IsLive || room.Model == null ? null : InternalModuleFreeIva.GetForModel(room.Model);
			return module == null ? null : module.Centrifuge;
		}

		public static bool IsSpinning(Room room)
		{
			ICentrifuge motor = MotorOf(room);
			return motor != null && Mathf.Abs(motor.CurrentSpinRate) > 1;
		}

		// FreeIva lets go of the ring when you get out of it by the ladder. For a kerbal who's put somewhere, tell it which it is now.
		public static void Hold(KerbalIvaController kerbal, Room room)
		{
			Traverse body = Traverse.Create(kerbal);
			body.Field("currentCentrifuge").SetValue(IsSpinning(room) ? MotorOf(room) : null);
			body.Method("UpdateGravity").GetValue();
			kerbal.OrientToGravity();
		}
	}
}
