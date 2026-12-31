using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	public enum ChangeKind { Added, Moved, Removed }

	// One thing the player did to a cabin. Positions are in the cabin's own space.
	public class Change
	{
		public ChangeKind Kind;
		public string Item = "";
		public Vector3 Position;
		public Quaternion Rotation = Quaternion.identity;
		public float Scale = 1;
		public int Seats;
		public List<int> StockSeats = new List<int>(); // which of the cabin's own seats go with it
		public SitSpot Sit; // where the kerbal goes, for an added seat
		public Device Device; // for something that works

		public Change Copy()
		{
			Change copy = (Change)MemberwiseClone();
			if (Device != null) copy.Device = Device.Copy();
			return copy;
		}
	}

	// Everything the player changed in one cabin
	public class Layout
	{
		public string Interior = "";
		public List<Change> Changes = new List<Change>();
		public Dictionary<string, int> Ways = new Dictionary<string, int>(); // what's left of the wall and door at each hatch

		public Dictionary<string, bool> Doors = new Dictionary<string, bool>(); // whether the door at each hatch is on this side
		public HashSet<string> Sealed = new HashSet<string>(); // exits that were taken out

		public bool IsEmpty { get { return Changes.Count == 0 && Ways.Count == 0 && Doors.Count == 0 && Sealed.Count == 0; } }

		// How many seats more or fewer than the cabin came with
		public int ExtraSeats
		{
			get
			{
				int extra = 0;
				foreach (Change change in Changes)
				{
					if (change.Kind == ChangeKind.Added) extra += change.Seats;
					if (change.Kind == ChangeKind.Removed) extra -= change.Seats;
				}
				return extra;
			}
		}

		public Layout Copy()
		{
			Layout copy = new Layout { Interior = Interior };
			foreach (Change change in Changes) copy.Changes.Add(change.Copy());
			copy.Ways = new Dictionary<string, int>(Ways);
			copy.Doors = new Dictionary<string, bool>(Doors);
			copy.Sealed = new HashSet<string>(Sealed);
			return copy;
		}

		public void Save(ConfigNode node)
		{
			node.AddValue("name", Interior);
			foreach (KeyValuePair<string, int> way in Ways)
			{
				ConfigNode entry = node.AddNode("DOORWAY");
				entry.AddValue("hatch", way.Key);
				entry.AddValue("state", way.Value >= 0 && way.Value < Way.StateNames.Length ? Way.StateNames[way.Value] : Way.StateNames[0]);
			}
			foreach (KeyValuePair<string, bool> door in Doors)
			{
				ConfigNode entry = node.AddNode("DOOR");
				entry.AddValue("hatch", door.Key);
				entry.AddValue("opens", door.Value ? "In" : "Out");
			}
			foreach (string hatch in Sealed) node.AddNode("NOEXIT").AddValue("hatch", hatch);
			foreach (Change change in Changes)
			{
				ConfigNode entry = node.AddNode(change.Kind.ToString().ToUpperInvariant());
				entry.AddValue("item", change.Item);
				if (change.Kind != ChangeKind.Removed)
				{
					entry.AddValue("position", Write(change.Position.x, change.Position.y, change.Position.z));
					entry.AddValue("rotation", Write(change.Rotation.x, change.Rotation.y, change.Rotation.z, change.Rotation.w));
					if (change.Scale != 1) entry.AddValue("scale", Write(change.Scale));
				}
				if (change.Seats != 0) entry.AddValue("seats", change.Seats.ToString(CultureInfo.InvariantCulture));
				foreach (int seat in change.StockSeats) entry.AddValue("seat", seat.ToString(CultureInfo.InvariantCulture));
				if (change.Device != null)
				{
					entry.AddValue("device", change.Device.Id);
					if (!change.Device.IsBuilt) entry.AddValue("built", change.Device.Done.ToString("0.########", CultureInfo.InvariantCulture));
					if (change.Device.Free > 0) entry.AddValue("free", change.Device.Free.ToString("0.########", CultureInfo.InvariantCulture));
				}
				if (change.Sit != null) SaveSit(change.Sit, entry.AddNode("SIT"));
			}
		}

		public static Layout Load(ConfigNode node)
		{
			Layout layout = new Layout { Interior = node.GetValue("name") ?? "" };
			foreach (ConfigNode entry in node.GetNodes("DOORWAY"))
			{
				string hatch = entry.GetValue("hatch");
				int state = System.Array.IndexOf(Way.StateNames, entry.GetValue("state"));
				if (!string.IsNullOrEmpty(hatch) && state >= 0) layout.Ways[hatch] = state;
			}
			foreach (ConfigNode entry in node.GetNodes("DOOR")) if (!string.IsNullOrEmpty(entry.GetValue("hatch"))) layout.Doors[entry.GetValue("hatch")] = entry.GetValue("opens") != "Out";
			foreach (ConfigNode entry in node.GetNodes("NOEXIT")) if (!string.IsNullOrEmpty(entry.GetValue("hatch"))) layout.Sealed.Add(entry.GetValue("hatch"));
			foreach (ConfigNode entry in node.GetNodes())
			{
				Change change = new Change { Item = entry.GetValue("item") ?? "" };
				if (entry.name == "ADDED") change.Kind = ChangeKind.Added;
				else if (entry.name == "MOVED") change.Kind = ChangeKind.Moved;
				else if (entry.name == "REMOVED") change.Kind = ChangeKind.Removed;
				else continue;
				if (change.Item == "") continue;

				float[] position = Read(entry.GetValue("position"), 3), rotation = Read(entry.GetValue("rotation"), 4), scale = Read(entry.GetValue("scale"), 1);
				if (change.Kind != ChangeKind.Removed && (position == null || rotation == null)) continue;
				if (position != null) change.Position = new Vector3(position[0], position[1], position[2]);
				if (rotation != null) change.Rotation = Normalized(new Quaternion(rotation[0], rotation[1], rotation[2], rotation[3]));
				if (scale != null && scale[0] > 0.01f) change.Scale = scale[0];
				int seats;
				if (int.TryParse(entry.GetValue("seats"), NumberStyles.Integer, CultureInfo.InvariantCulture, out seats)) change.Seats = seats;
				foreach (string text in entry.GetValues("seat")) if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out seats)) change.StockSeats.Add(seats);
				if (entry.HasNode("SIT")) change.Sit = LoadSit(entry.GetNode("SIT"));
				if (Device.Is(change.Item) || change.Kind == ChangeKind.Added && Lamp.IsLamp(change.Item))
				{
					change.Device = Device.For(change.Item, true);
					if (!string.IsNullOrEmpty(entry.GetValue("device"))) change.Device.Id = entry.GetValue("device");
					else if (Lamp.IsSwitch(change.Device)) change.Device.Done = 0; // from before lamps had a switch
					double built, free;
					if (double.TryParse(entry.GetValue("built"), NumberStyles.Float, CultureInfo.InvariantCulture, out built)) change.Device.Done = Mathf.Clamp01((float)built) >= 1 ? 0.999999 : System.Math.Max(0, built);
					if (double.TryParse(entry.GetValue("free"), NumberStyles.Float, CultureInfo.InvariantCulture, out free)) change.Device.Free = System.Math.Max(0, System.Math.Min(1, free));
				}
				layout.Changes.Add(change);
			}
			return layout;
		}

		static void SaveSit(SitSpot sit, ConfigNode node)
		{
			node.AddValue("position", Write(sit.Position.x, sit.Position.y, sit.Position.z));
			node.AddValue("rotation", Write(sit.Rotation.x, sit.Rotation.y, sit.Rotation.z, sit.Rotation.w));
			if (sit.KerbalScale != Vector3.one) node.AddValue("kerbalScale", Write(sit.KerbalScale.x, sit.KerbalScale.y, sit.KerbalScale.z));
			if (sit.KerbalOffset != Vector3.zero) node.AddValue("kerbalOffset", Write(sit.KerbalOffset.x, sit.KerbalOffset.y, sit.KerbalOffset.z));
			if (sit.EyeOffset != Vector3.zero) node.AddValue("eyeOffset", Write(sit.EyeOffset.x, sit.EyeOffset.y, sit.EyeOffset.z));
			if (sit.Helmet) node.AddValue("helmet", "True");
		}

		static SitSpot LoadSit(ConfigNode node)
		{
			SitSpot sit = new SitSpot { Helmet = node.GetValue("helmet") == "True" };
			float[] position = Read(node.GetValue("position"), 3), rotation = Read(node.GetValue("rotation"), 4);
			float[] kerbalScale = Read(node.GetValue("kerbalScale"), 3), kerbalOffset = Read(node.GetValue("kerbalOffset"), 3), eyeOffset = Read(node.GetValue("eyeOffset"), 3);
			if (position != null) sit.Position = new Vector3(position[0], position[1], position[2]);
			if (rotation != null) sit.Rotation = Normalized(new Quaternion(rotation[0], rotation[1], rotation[2], rotation[3]));
			if (kerbalScale != null) sit.KerbalScale = new Vector3(kerbalScale[0], kerbalScale[1], kerbalScale[2]);
			if (kerbalOffset != null) sit.KerbalOffset = new Vector3(kerbalOffset[0], kerbalOffset[1], kerbalOffset[2]);
			if (eyeOffset != null) sit.EyeOffset = new Vector3(eyeOffset[0], eyeOffset[1], eyeOffset[2]);
			return sit;
		}

		static Quaternion Normalized(Quaternion q)
		{
			float length = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
			return length < 1e-4f ? Quaternion.identity : new Quaternion(q.x / length, q.y / length, q.z / length, q.w / length);
		}

		static string Write(params float[] numbers)
		{
			string[] parts = new string[numbers.Length];
			for (int i = 0; i < parts.Length; ++i) parts[i] = numbers[i].ToString("0.######", CultureInfo.InvariantCulture);
			return string.Join(",", parts);
		}

		static float[] Read(string text, int count)
		{
			if (string.IsNullOrEmpty(text)) return null;
			string[] parts = text.Split(',');
			if (parts.Length != count) return null;
			float[] numbers = new float[count];
			for (int i = 0; i < count; ++i)
			{
				if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[i]) || float.IsNaN(numbers[i]) || float.IsInfinity(numbers[i])) return null;
			}
			return numbers;
		}
	}
}
