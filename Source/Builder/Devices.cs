using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FreeBuildIVA.Builder
{
	// Keeps the real parts in step with the objects in the cabins: makes them, moves them along and takes them away
	public static class Devices
	{
		public static Part Find(Part cabin, string id)
		{
			if (cabin == null) return null;
			foreach (Part child in cabin.children)
			{
				ModuleCabinDevice module = ModuleCabinDevice.On(child);
				if (module != null && module.IsInside && module.inside == id) return child;
			}
			return null;
		}

		// Where the object stands, as seen from the part its cabin belongs to
		static void Spot(Room room, Item item, out Vector3 position, out Quaternion rotation)
		{
			Vector3 at;
			Quaternion turn;
			room.WhereIsPart(out at, out turn);
			position = Quaternion.Inverse(turn) * (item.Body.position - at);
			rotation = Quaternion.Inverse(turn) * item.Body.rotation;
		}

		static void Attach(Part part, Part cabin)
		{
			part.attachMode = AttachModes.SRF_ATTACH;
			if (part.srfAttachNode != null) part.srfAttachNode.attachedPart = cabin;
		}

		static void PlaceAt(Part part, Vector3 position, Quaternion rotation)
		{
			part.transform.localPosition = position;
			part.transform.localRotation = rotation;
			part.attPos0 = position;
			part.attRotation0 = rotation;
			part.attPos = Vector3.zero;
			part.attRotation = Quaternion.identity;
		}

		// What's in the cabins now, each with the item it belongs to
		static Dictionary<Device, Item> Present(List<Room> rooms)
		{
			Dictionary<Device, Item> present = new Dictionary<Device, Item>();
			foreach (Room room in rooms) foreach (Item item in room.Items) if (item.Device != null && !item.Gone) present[item.Device] = item;
			return present;
		}

		// ---- in the hangar ----

		// Once the player is done. Returns whether anything had to change.
		public static bool Build(List<Room> rooms)
		{
			Dictionary<Device, Item> present = Present(rooms);
			HashSet<Part> keep = new HashSet<Part>();
			foreach (KeyValuePair<Device, Item> pair in present)
			{
				Device device = pair.Key;
				device.Done = 1;
				if (device.Real == null) device.Real = Find(pair.Value.Room.Part, device.Id);
				if (device.Real != null && !keep.Add(device.Real)) device.Real = null; // two copies of a cabin
			}
			bool hasChanged = false;
			foreach (Room room in rooms)
			{
				if (room.Part == null) continue;
				foreach (Part child in room.Part.children.ToArray())
				{
					if (!ModuleCabinDevice.IsHidden(child) || keep.Contains(child)) continue;
					Delete(child);
					hasChanged = true;
				}
			}
			foreach (KeyValuePair<Device, Item> pair in present)
			{
				try { hasChanged |= Fit(pair.Key, pair.Value); }
				catch (Exception error) { Debug.LogError("[FreeBuildIVA] couldn't put " + pair.Key.PartName + " in: " + error); }
			}
			return hasChanged;
		}

		static bool Fit(Device device, Item item)
		{
			Vector3 position;
			Quaternion rotation;
			Part cabin = item.Room.Part;
			Spot(item.Room, item, out position, out rotation);
			if (device.Real == null) { device.Real = Make(device, cabin, position, rotation); return device.Real != null; }
			if (device.Real.parent != cabin)
			{
				Rename(device, item, cabin);
				device.Real.setParent(cabin);
				device.Real.transform.SetParent(cabin.transform, true);
				Attach(device.Real, cabin);
			}
			else if ((device.Real.transform.localPosition - position).sqrMagnitude < 1e-6f && Quaternion.Angle(device.Real.transform.localRotation, rotation) < 0.1f) return false;
			PlaceAt(device.Real, position, rotation);
			return true;
		}

		// Another cabin may have one by that name already, if it's a copy
		static void Rename(Device device, Item item, Part cabin)
		{
			device.Id = Device.NewId();
			ModuleCabinDevice.On(device.Real).inside = device.Id;
			ModuleInteriorLayout module = ModuleInteriorLayout.On(cabin);
			if (module != null) module.Set(item.Room.Write());
		}

		// No announcement for each part: the game thinks those are about whatever is hanging on the mouse, and throws it away.
		// The one for the whole ship comes when the builder closes.
		static Part Make(Device device, Part cabin, Vector3 position, Quaternion rotation)
		{
			AvailablePart info = device.Info;
			if (info == null || EditorLogic.fetch == null || EditorLogic.fetch.ship == null) return null;
			Part part = Object.Instantiate(info.partPrefab);
			part.gameObject.SetActive(true);
			part.name = info.name;
			part.partInfo = info;
			part.persistentId = FlightGlobals.CheckPartpersistentId(part.persistentId, part, false, true);
			ModuleCabinDevice.On(part).PutInside(device.Id);
			Lamp.SwitchOn(part);
			part.InitializeModules();
			ModuleInventoryPart cargo = part.FindModuleImplementing<ModuleInventoryPart>();
			if (cargo != null) cargo.SetInventoryDefaults();
			part.transform.SetParent(cabin.transform, true);
			PlaceAt(part, position, rotation);
			part.isAttached = true;
			part.setParent(cabin);
			Attach(part, cabin);
			part.inverseStage = cabin.inverseStage;
			EditorLogic.fetch.ship.Add(part);
			part.onAttach(cabin, true);
			return part;
		}

		static void Delete(Part part)
		{
			part.setParent(null);
			if (EditorLogic.fetch != null && EditorLogic.fetch.ship != null) EditorLogic.fetch.ship.Remove(part);
			part.OnDelete();
			Object.Destroy(part.gameObject);
		}

		// ---- in flight ----

		// Once the player is done: take apart what they took out, and bring along what they moved
		public static void Rearrange(List<Room> rooms, List<Device> gone)
		{
			Dictionary<Device, Item> present = Present(rooms);
			foreach (Device device in gone)
			{
				if (present.ContainsKey(device)) continue;
				Part cabin = device.Real != null ? device.Real.parent : rooms.Count > 0 ? rooms[0].Part : null;
				if (cabin == null) continue;
				double part = device.Paid;
				if (device.Real != null) TakeOut(device.Real);
				if (part > 0 && device.Info != null) GiveBack(cabin, device.Info, part);
			}
			foreach (KeyValuePair<Device, Item> pair in present)
			{
				Device device = pair.Key;
				Part cabin = pair.Value.Room.Part;
				if (!device.IsBuilt || cabin == null) continue;
				if (device.Real == null) device.Real = Find(cabin, device.Id);
				if (device.Real == null) continue;
				Vector3 position;
				Quaternion rotation;
				Spot(pair.Value.Room, pair.Value, out position, out rotation);
				try
				{
					if (device.Real.parent != cabin)
					{
						ProtoPartSnapshot same = new ProtoPartSnapshot(device.Real, null, true);
						Rename(device, pair.Value, cabin);
						TakeOut(device.Real);
						device.Real = Install(same, device, cabin, position, rotation);
					}
					else
					{
						PlaceAt(device.Real, position, rotation);
						device.Real.UpdateOrgPosAndRot(device.Real.vessel.rootPart);
					}
				}
				catch (Exception error) { Debug.LogError("[FreeBuildIVA] couldn't move " + device.PartName + ": " + error); }
			}
		}

		static void TakeOut(Part part)
		{
			Vessel vessel = part.vessel;
			foreach (PartResource resource in part.Resources) if (resource.amount > 0) ModuleCabinDevice.Move(part, resource, -resource.amount); // what's left in it stays aboard
			part.OnDetachFlight();
			part.gameObject.SetActive(false);
			Object.Destroy(part.gameObject);
			GameEvents.onVesselWasModified.Fire(vessel);
		}

		static void GiveBack(Part cabin, AvailablePart info, double share)
		{
			foreach (Building.Material material in Building.Recipe) cabin.RequestResource(material.Resource.id, -Building.Needed(info, material) * share, ResourceFlowMode.ALL_VESSEL);
		}

		// A device that's just been finished. It comes empty, unless everything's free: then it's like a new one from the hangar.
		public static Part Finish(Device device, Change change, ModuleInteriorLayout module)
		{
			AvailablePart info = device.Info;
			Part cabin = module.part;
			Part model = Object.Instantiate(info.partPrefab);
			model.gameObject.SetActive(true);
			model.partInfo = info;
			model.name = info.name;
			Lamp.SwitchOn(model);
			model.InitializeModules();
			ProtoPartSnapshot fresh;
			try { fresh = new ProtoPartSnapshot(model, null, true); }
			finally { model.gameObject.SetActive(false); Object.Destroy(model.gameObject); }
			if (!Cheats.IsInstant && !Cheats.IsPaidFor) foreach (ProtoPartResourceSnapshot resource in fresh.resources) resource.amount = 0;

			// the cabin's own space is turned and moved from its part's, see InternalModel.Initialize
			Vector3 position;
			Quaternion rotation;
			module.Spot(change, out position, out rotation);
			return Install(fresh, device, cabin, position, rotation);
		}

		static Part Install(ProtoPartSnapshot snapshot, Device device, Part cabin, Vector3 position, Quaternion rotation)
		{
			foreach (ProtoPartModuleSnapshot saved in snapshot.modules) if (saved.moduleName == "ModuleCabinDevice") saved.moduleValues.SetValue("inside", device.Id, true);
			snapshot.persistentId = 0;
			Part part = snapshot.CreatePart();
			part.partInfo = snapshot.partInfo;
			ModuleCabinDevice.On(part).PutInside(device.Id);
			part.isAttached = true;
			part.transform.position = cabin.transform.TransformPoint(position);
			part.transform.rotation = cabin.transform.rotation * rotation;
			part.packed = cabin.packed;
			part.missionID = cabin.missionID;
			part.launchID = cabin.launchID;
			part.flagURL = cabin.flagURL;
			part.inverseStage = cabin.inverseStage;
			Attach(part, cabin);
			part.attPos0 = position;
			part.attRotation0 = rotation;
			part.OnAttachFlight(cabin);
			return part;
		}

		// ---- the part's own menu ----

		public static void OpenMenu(Part part)
		{
			if (part == null || UIPartActionController.Instance == null) return;
			UIPartActionController.Instance.SpawnPartActionWindow(part);
		}
	}
}
