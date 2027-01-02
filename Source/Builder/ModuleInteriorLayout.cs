using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Sits on every part with a cabin: remembers the player's changes and puts "Edit interior" in the right-click menu
	public class ModuleInteriorLayout : PartModule
	{
		public const string LayoutNode = "INTERIOR";

		readonly Dictionary<string, Layout> layouts = new Dictionary<string, Layout>();

		// The same again as text. When the VAB copies a part, plain text is all that comes along.
		[SerializeField]
		string packed = "";

		void Pack()
		{
			if (layouts.Count == 0) { packed = ""; return; }
			ConfigNode node = new ConfigNode("PACKED");
			foreach (Layout layout in layouts.Values) layout.Save(node.AddNode(LayoutNode));
			packed = node.ToString();
		}

		public override void OnAwake()
		{
			base.OnAwake();
			if (layouts.Count > 0 || string.IsNullOrEmpty(packed)) return;
			ConfigNode node = ConfigNode.Parse(packed);
			if (node != null && node.HasNode("PACKED")) node = node.GetNode("PACKED");
			if (node != null) Read(node);
		}

		void Read(ConfigNode node)
		{
			sites = null;
			layouts.Clear();
			foreach (ConfigNode entry in node.GetNodes(LayoutNode))
			{
				Layout layout = Layout.Load(entry);
				if (!layout.IsEmpty) layouts[layout.Interior] = layout;
			}
		}

		[KSPEvent(guiName = "Edit interior", active = true, guiActive = true, guiActiveEditor = true, guiActiveUncommand = true, requireFullControl = false)]
		public void EditInterior()
		{
			Session.Open(part);
		}

		public string InteriorName
		{
			get
			{
				if (part.internalModel != null) return part.internalModel.internalName;
				// the Reviva mod lets the player choose between interiors
				PartModule chooser = part.Modules.Contains("ModuleIVASwitch") ? part.Modules["ModuleIVASwitch"] : null;
				string chosen = chooser == null ? null : chooser.Fields.GetValue("internalName") as string;
				if (!string.IsNullOrEmpty(chosen)) return chosen;
				ConfigNode config = part.partInfo == null ? null : part.partInfo.internalConfig;
				return config == null ? null : config.GetValue("name");
			}
		}

		public static ModuleInteriorLayout On(Part part)
		{
			return part == null ? null : part.FindModuleImplementing<ModuleInteriorLayout>();
		}

		public Layout Find(string interior)
		{
			Layout layout;
			return interior != null && layouts.TryGetValue(interior, out layout) ? layout : null;
		}

		public void Set(Layout layout)
		{
			if (layout.IsEmpty) layouts.Remove(layout.Interior);
			else layouts[layout.Interior] = layout;
			sites = null;
			Pack();
			UpdateCrewCapacity();
			Domes.ShowChairs(part);
			Domes.ShowThings(part);
		}

		public override void OnLoad(ConfigNode node)
		{
			base.OnLoad(node);
			if (HighLogic.LoadedScene == GameScenes.LOADING) return;
			Read(node);
			Pack();
			UpdateCrewCapacity();
		}

		public override void OnSave(ConfigNode node)
		{
			base.OnSave(node);
			foreach (Layout layout in layouts.Values) layout.Save(node.AddNode(LayoutNode));
		}

		// Copying a part in the VAB copies its interior too
		public override void OnCopy(PartModule fromModule)
		{
			base.OnCopy(fromModule);
			ModuleInteriorLayout from = fromModule as ModuleInteriorLayout;
			if (from == null) return;
			sites = null;
			layouts.Clear();
			foreach (Layout layout in from.layouts.Values) layouts[layout.Interior] = layout.Copy();
			Pack();
			UpdateCrewCapacity();
			Domes.ShowChairs(part);
			Domes.ShowThings(part);
		}

		public override void OnStart(StartState state)
		{
			base.OnStart(state);
			Events["EditInterior"].active = InteriorName != null && !ModuleCabinDevice.IsHidden(part);
			UpdateCrewCapacity();
			ShowDevices();
			Domes.ShowChairs(part);
			Domes.ShowThings(part);
		}

		// Early on it may not be known yet which interior was chosen. If just one was changed, it's that one.
		Layout Only
		{
			get
			{
				if (layouts.Count != 1 || part.internalModel != null) return null;
				foreach (Layout layout in layouts.Values) return layout;
				return null;
			}
		}

		// What was changed in here: in the cabin, and in the still middle of a centrifuge
		IEnumerable<Layout> InUse
		{
			get
			{
				string name = InteriorName;
				Layout layout = Find(name) ?? Only, core = Find(Ring.CoreOf(name));
				if (layout != null) yield return layout;
				if (core != null && core != layout) yield return core;
			}
		}

		// ---- things in here that work ----

		[KSPField(isPersistant = true)]
		public double lastWork; // when the engineers were last busy in here

		[KSPField(guiName = "Building", guiActive = false, groupName = "InteriorBuilder", groupDisplayName = "Equipment")]
		public string building = "";

		public string Waiting; // what the work is waiting for
		List<Change> sites; // what's still being built
		float nextWork;

		List<Change> Sites
		{
			get
			{
				if (sites != null) return sites;
				sites = new List<Change>();
				foreach (Layout layout in InUse) foreach (Change change in layout.Changes) if (change.Kind == ChangeKind.Added && change.Device != null && !change.Device.IsBuilt) sites.Add(change);
				return sites;
			}
		}

		void FixedUpdate()
		{
			if (!HighLogic.LoadedSceneIsFlight || vessel == null || !vessel.loaded || Time.unscaledTime < nextWork) return;
			nextWork = Time.unscaledTime + 0.2f;
			if (!vessel.packed) foreach (Change site in Sites.ToArray()) if (Lamp.IsSwitch(site.Device)) Connect(site);
			if (Sites.Count == 0)
			{
				lastWork = 0;
				Waiting = null;
				if (Fields["building"].guiActive) Fields["building"].guiActive = false;
				return;
			}
			double now = Planetarium.GetUniversalTime(), passed = lastWork > 0 && lastWork < now ? now - lastWork : 0;
			lastWork = now;
			bool isInstant = Cheats.IsInstant;
			Waiting = isInstant ? null : Building.Problem(vessel);
			if (isInstant) foreach (Change site in Sites.ToArray()) Work(site, double.MaxValue);
			else if (Waiting == null && passed > 0)
			{
				int all = 0;
				foreach (Part other in vessel.parts)
				{
					ModuleInteriorLayout module = On(other);
					if (module != null) all += module.Sites.Count;
				}
				double hours = Building.Productivity(vessel) * passed / 3600 / Mathf.Max(1, all);
				foreach (Change site in Sites.ToArray()) Work(site, hours);
			}
			Fields["building"].guiActive = Sites.Count > 0;
			if (Sites.Count > 0) building = Names.OfSource(Sites[0].Item) + " " + (Sites[0].Device.Done * 100).ToString("0") + "%" + (Waiting == null ? "" : ", " + Waiting);
		}

		// A lamp costs nothing and nobody has to work for it, but its switch is a part, and those only come once the ship moves normally
		void Connect(Change site)
		{
			sites.Remove(site);
			if (site.Device.Info == null) return;
			site.Device.Done = 1;
			try { site.Device.Real = Devices.Finish(site.Device, site, this); }
			catch (System.Exception error) { Debug.LogError("[FreeBuildIVA] a lamp has no switch: " + error); }
		}

		void Work(Change site, double hours)
		{
			if (Lamp.IsSwitch(site.Device)) return;
			Device device = site.Device;
			AvailablePart info = device.Info;
			if (info == null) return;
			double most = vessel.packed ? 0.9999 : 1; // the last bit waits until the ship moves normally again
			double share = System.Math.Min(hours / System.Math.Max(1e-6, Building.HoursFor(info)), most - device.Done);
			bool isFree = Cheats.IsInstant || Cheats.IsPaidFor;
			if (!isFree) foreach (Building.Material material in Building.Recipe)
			{
				double needed = Building.Needed(info, material), aboard = Building.Aboard(part, material.Resource);
				if (aboard < needed * 1e-6 && device.Done < most) Waiting = "It needs more " + material.Resource.displayName;
				share = System.Math.Min(share, aboard / needed);
			}
			if (share <= 0) return;
			if (isFree) device.Free += share;
			else foreach (Building.Material material in Building.Recipe) part.RequestResource(material.Resource.id, Building.Needed(info, material) * share, ResourceFlowMode.ALL_VESSEL);
			device.Done += share;
			if (device.Done < 0.9999999) return;
			device.Done = 0.9999999;
			if (vessel.packed) return;
			device.Done = 1;
			sites = null;
			try { device.Real = Devices.Finish(device, site, this); }
			catch (System.Exception error) { Debug.LogError("[FreeBuildIVA] couldn't finish " + device.PartName + ": " + error); }
			ShowDevices();
			Domes.ShowThings(part);
			string news = info.title + " is ready";
			if (Session.Current != null) Session.Current.Tell(news); else ScreenMessages.PostScreenMessage(news, 5, ScreenMessageStyle.UPPER_CENTER);
		}

		// Where something in this cabin is, as seen from the part
		public void Spot(Change change, out Vector3 position, out Quaternion rotation)
		{
			Vector3 scale = Vector3.one;
			if (part.internalModel != null) scale = part.internalModel.transform.localScale;
			else if (part.partInfo.internalConfig != null) part.partInfo.internalConfig.TryGetValue("scaleAll", ref scale);
			position = Room.InPart * Vector3.Scale(change.Position, scale);
			rotation = Room.InPart * change.Rotation;
		}

		// The things in here can't be clicked from outside, so the cabin's own menu has a button for each
		readonly List<BaseEvent> buttons = new List<BaseEvent>();
		readonly List<Part> shown = new List<Part>();

		public void ShowDevices()
		{
			if (part == null) return;
			shown.Clear();
			foreach (Part child in part.children) if (ModuleCabinDevice.IsHidden(child)) shown.Add(child);
			while (buttons.Count < shown.Count)
			{
				int number = buttons.Count;
				KSPEvent look = new KSPEvent { guiName = "", active = true, guiActive = true, guiActiveEditor = true, guiActiveUncommand = true, requireFullControl = false, groupName = "InteriorBuilder", groupDisplayName = "Equipment" };
				BaseEvent button = new BaseEvent(Events, "OpenDevice" + number, () => { if (number < shown.Count) Devices.OpenMenu(shown[number]); }, look);
				Events.Add(button);
				buttons.Add(button);
			}
			for (int i = 0; i < buttons.Count; ++i)
			{
				bool isUsed = i < shown.Count;
				bool isLamp = isUsed && shown[i].partInfo.name == Lamp.SwitchPart; // in flight you click on the lamp itself, and there can be a lot of them
				buttons[i].active = buttons[i].guiActiveEditor = isUsed;
				buttons[i].guiActive = isUsed && !isLamp;
				if (isUsed) buttons[i].guiName = isLamp ? NameOfLamp(ModuleCabinDevice.On(shown[i]).inside) : shown[i].partInfo.title;
			}
			MonoUtilities.RefreshPartContextWindow(part);
		}

		string NameOfLamp(string id)
		{
			foreach (Layout layout in InUse) foreach (Change change in layout.Changes) if (change.Device != null && change.Device.Id == id) return Names.OfSource(change.Item);
			return "Lamp";
		}

		void UpdateCrewCapacity()
		{
			if (part == null || part.partInfo == null || part.partInfo.partPrefab == null) return;
			Layout layout = Find(InteriorName) ?? Only;
			if (FitFolding(layout)) return;
			int stock = part.partInfo.partPrefab.CrewCapacity, wanted = CapacityWith(part.partInfo, layout);
			if (wanted == stock && !changedCapacity) return;
			changedCapacity = wanted != stock;
			part.CrewCapacity = wanted;
		}

		bool changedCapacity;

		// Station Parts' centrifuges and inflatable cabins hold nobody until they're unfolded, and keep the number for then themselves
		bool FitFolding(Layout layout)
		{
			if (!Settings.SeatsSetCrewCapacity || part.partInfo.partPrefab.CrewCapacity > 0) return false;
			foreach (PartModule module in part.Modules)
			{
				if (module.moduleName != "ModuleDeployableCentrifuge" && module.moduleName != "ModuleDeployableHabitat") continue;
				int number = part.Modules.IndexOf(module);
				PartModule stock = number < part.partInfo.partPrefab.Modules.Count ? part.partInfo.partPrefab.Modules[number] : null;
				if (stock == null || stock.moduleName != module.moduleName) stock = part.partInfo.partPrefab.Modules[module.moduleName];
				object usual = stock.Fields.GetValue("DeployedCrewCapacity"), now = module.Fields.GetValue("DeployedCrewCapacity");
				if (!(usual is int) || !(now is int)) return false;
				int wanted = Mathf.Max(0, (int)usual + (layout == null ? 0 : layout.ExtraSeats)), before = (int)now;
				if (wanted == before) return true;
				module.Fields.SetValue("DeployedCrewCapacity", wanted);
				if (part.CrewCapacity == before && before > 0) part.CrewCapacity = wanted; // it's unfolded
				return true;
			}
			return false;
		}

		// Crew capacity follows the seats. Folding parts manage their own capacity, so those are left alone.
		public static int CapacityWith(AvailablePart info, Layout layout)
		{
			int stock = info.partPrefab.CrewCapacity;
			if (layout == null || layout.ExtraSeats == 0 || !Settings.SeatsSetCrewCapacity || ManagesOwnCapacity(info.partPrefab)) return stock;
			return Mathf.Max(0, stock + layout.ExtraSeats);
		}

		static bool ManagesOwnCapacity(Part prefab)
		{
			if (prefab.CrewCapacity > 0) return false;
			foreach (PartModule module in prefab.Modules)
			{
				string name = module.moduleName;
				if (name.Contains("Deploy") || name.Contains("Inflat") || name.Contains("AnimateGeneric") || name.Contains("Habitat") || name.Contains("Centrifuge")) return true;
			}
			return false;
		}
	}
}
