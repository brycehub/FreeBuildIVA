using System.Collections.Generic;
using FreeIva;
using HarmonyLib;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Getting into a freezer and out again, for kerbals inside. For your own kerbal it works like a seat: Y gets in and out, and
	// you step out right in front of it, on your feet. The others go back to the seat they came from.
	public static class InAndOut
	{
		class Origin
		{
			public InternalSeat Seat;
			public Vector3? Spot; // where the player stood, in the space of the cabin with the freezer
		}

		static readonly Dictionary<string, Origin> origins = new Dictionary<string, Origin>();

		static KerbalIvaAddon Walker { get { return KerbalIvaAddon.Instance; } }
		static bool IsFull(Part part) { return part.protoModuleCrew.Count + ModuleCabinDevice.Frozen(part) >= part.CrewCapacity; }
		static bool IsMe(ProtoCrewMember crew) { return crew.KerbalRef != null && CameraManager.Instance.IVACameraActiveKerbal == crew.KerbalRef; }

		static ScreenMessage hint;

		public static void ShowHint() { hint = ScreenMessages.PostScreenMessage("Get out [" + FreeIva.Settings.UnbuckleKey + "]", 3, ScreenMessageStyle.LOWER_CENTER); }

		// ---- seats ----

		public static void Remember(ProtoCrewMember crew, Part freezer)
		{
			Origin origin = new Origin { Seat = crew.seat };
			KerbalIvaController body = Walker == null ? null : Walker.KerbalIva;
			Room room = Ring.RoomWith(freezer);
			if (DeviceMenu.IsInside && IsMe(crew) && body != null && body.gameObject.activeInHierarchy && room != null) origin.Spot = room.Root.InverseTransformPoint(body.transform.position);
			origins[crew.name] = origin;
		}

		static bool HasRoom(Part part) { return part != null && part.internalModel != null && part.protoModuleCrew.Count < part.CrewCapacity; }

		// For somebody who gets out: where they came from, wherever that is, or else the nearest one in the cabin, or any other
		public static InternalSeat SeatOutside(ProtoCrewMember crew, Part freezer)
		{
			Origin origin;
			InternalSeat old = origins.TryGetValue(crew.name, out origin) ? origin.Seat : null;
			if (old != null && !old.taken && old.internalModel != null && HasRoom(old.internalModel.part) && old.internalModel.part.vessel == freezer.vessel) return old;
			Vector3 near = freezer.internalModel == null ? Vector3.zero : freezer.internalModel.transform.position;
			InternalSeat seat = HasRoom(freezer.parent) ? SeatIn(freezer.parent, near) : null;
			foreach (Part part in freezer.vessel.parts) if (seat == null && HasRoom(part) && !ModuleCabinDevice.IsHidden(part)) seat = SeatIn(part, near);
			return seat;
		}

		public static InternalSeat SeatIn(Part to, Vector3 near)
		{
			if (to.internalModel == null) return null;
			InternalSeat best = null;
			float nearest = float.MaxValue;
			foreach (InternalSeat seat in to.internalModel.seats)
			{
				if (seat == null || seat.taken || seat.seatTransform == null) continue;
				float distance = (seat.seatTransform.position - near).sqrMagnitude;
				if (distance >= nearest) continue;
				nearest = distance;
				best = seat;
			}
			return best;
		}

		// While you're inside, everything has to stay where it is, so only this one kerbal changes places. Returns whether that worked.
		public static bool Move(ProtoCrewMember crew, Part freezer, bool isOut)
		{
			if (Walker == null || crew.seat == null || crew.KerbalRef == null || freezer.internalModel == null) return false;
			InternalSeat seat = isOut ? SeatOutside(crew, freezer) : SeatIn(freezer, freezer.internalModel.transform.position);
			if (seat == null) return false;
			if (!IsMe(crew)) Walker.MoveKerbalToSeat(crew, seat);
			else if (isOut) StepOut(crew, freezer, seat);
			else
			{
				Walker.TargetedSeat = seat;
				Walker.Buckle();
			}
			return true;
		}

		static void StepOut(ProtoCrewMember crew, Part freezer, InternalSeat seat)
		{
			Origin origin;
			origins.TryGetValue(crew.name, out origin);
			if (hint != null) ScreenMessages.RemoveMessage(hint);
			hint = null;
			Walker.MoveKerbalToSeat(crew, seat); // it's theirs while they walk around, that's how FreeIva does it
			Walker.TargetedSeat = null;
			Walker.Unbuckle(false);
			if (Walker.buckled) return; // there's no walking in this cabin
			KerbalIvaController body = Walker.KerbalIva;
			Room room = Ring.RoomWith(freezer); // the seat can be in another cabin
			Item item = room == null ? null : ItemOf(room, freezer);
			if (item == null) return;
			Vector3 middle, eye, up = room.Root.rotation * room.UpAt(room.Root.InverseTransformPoint(item.Center));
			if (!FindSpot(room, freezer, body, up, origin == null || !origin.Spot.HasValue ? (Vector3?)null : room.Root.TransformPoint(origin.Spot.Value), out middle, out eye)) return;
			FreeIva.FreeIva.SetCurrentPart(room.Model);
			body.transform.position = eye;
			body.KerbalRigidbody.position = eye;
			body.KerbalRigidbody.velocity = Vector3.zero;
			if (room.IsRing || room.IsCore) Ring.Hold(body, room);
			Vector3 away = Vector3.ProjectOnPlane(eye - middle, up);
			if (away.sqrMagnitude > 1e-4f) body.SetCameraOrientation(Quaternion.LookRotation(away, up));
		}

		// ---- standing in front of it ----

		static bool FindSpot(Room room, Part freezer, KerbalIvaController body, Vector3 up, Vector3? before, out Vector3 middle, out Vector3 eye)
		{
			middle = eye = Vector3.zero;
			Item item = room == null ? null : ItemOf(room, freezer);
			if (item == null) return false;
			middle = item.Center;
			float wide = body.KerbalCollider.radius, tall = body.StandingHeight;

			// back to where you got in, if that was right next to it
			if (before.HasValue && Distance(item, before.Value) < 1.2f && IsFree(room, body, before.Value, before.Value, wide))
			{
				eye = before.Value;
				return true;
			}

			Vector3 at = room.Root.InverseTransformPoint(middle), first = Vector3.ProjectOnPlane(room.Root.TransformPoint(room.CenterAt(at)) - middle, up);
			if (first.magnitude < 0.1f) first = Vector3.ProjectOnPlane(room.Root.rotation * room.FrontAt(at), up);
			first.Normalize();
			foreach (float further in new[] { 0.1f, 0.35f })
			{
				foreach (float turn in new[] { 0f, 45, -45, 90, -90, 135, -135, 180 })
				{
					Vector3 along = Quaternion.AngleAxis(turn, up) * first, spot = middle + along * (Reach(item, along) + wide + further), floor;
					if (!FindFloor(body, spot, up, out floor)) continue;
					eye = floor + up * (tall - wide + 0.03f);
					if (IsFree(room, body, eye, floor + up * (wide + 0.03f), wide) && !IsBehindWall(body, middle, eye)) return true;
				}
			}
			return false;
		}

		static Item ItemOf(Room room, Part freezer)
		{
			string id = ModuleCabinDevice.On(freezer).inside;
			foreach (Item item in room.Items) if (item.Device != null && item.Device.Id == id && !item.Gone && item.Body != null) return item;
			return null;
		}

		// How far it goes from its middle, that way
		static float Reach(Item item, Vector3 along)
		{
			Vector3 half = item.Bounds.extents;
			return Mathf.Abs(Vector3.Dot(item.Body.TransformVector(new Vector3(half.x, 0, 0)), along)) + Mathf.Abs(Vector3.Dot(item.Body.TransformVector(new Vector3(0, half.y, 0)), along)) + Mathf.Abs(Vector3.Dot(item.Body.TransformVector(new Vector3(0, 0, half.z)), along));
		}

		static float Distance(Item item, Vector3 spot) { return Vector3.Distance(spot, item.Body.TransformPoint(item.Bounds.ClosestPoint(item.Body.InverseTransformPoint(spot)))); }

		static bool IsReal(KerbalIvaController body, Collider collider) { return !collider.transform.IsChildOf(body.transform) && collider.GetComponentInParent<OwnCabin>() == null && collider.GetComponentInParent<Kerbal>() == null; }

		static bool FindFloor(KerbalIvaController body, Vector3 spot, Vector3 up, out Vector3 floor)
		{
			floor = Vector3.zero;
			float nearest = float.MaxValue;
			foreach (RaycastHit hit in Physics.RaycastAll(spot + up * 0.2f, -up, 3, 1 << 16, QueryTriggerInteraction.Ignore))
			{
				if (hit.distance >= nearest || !IsReal(body, hit.collider)) continue;
				nearest = hit.distance;
				floor = hit.point;
			}
			return nearest < float.MaxValue;
		}

		static bool IsFree(Room room, KerbalIvaController body, Vector3 eye, Vector3 feet, float wide)
		{
			foreach (Collider collider in Physics.OverlapCapsule(eye, feet, wide * 0.95f, 1 << 16, QueryTriggerInteraction.Ignore)) if (IsReal(body, collider)) return false;
			foreach (Item item in room.Items) // most equipment has no solid shape
			{
				if (item.Device == null || item.Gone || item.Body == null) continue;
				if (Distance(item, eye) < wide * 0.8f || Distance(item, (eye + feet) / 2) < wide * 0.8f || Distance(item, feet) < wide * 0.5f) return false;
			}
			return true;
		}

		static bool IsBehindWall(KerbalIvaController body, Vector3 middle, Vector3 eye)
		{
			foreach (RaycastHit hit in Physics.RaycastAll(middle, eye - middle, Vector3.Distance(middle, eye), 1 << 16, QueryTriggerInteraction.Ignore)) if (IsReal(body, hit.collider) && hit.collider.GetComponentInParent<InternalProp>() == null) return true;
			return false;
		}

		// Your own kerbal, wherever they are aboard. Their seat can be in any cabin, like after coming in from an EVA.
		public static ProtoCrewMember Me(Vessel vessel)
		{
			Kerbal eyes = DeviceMenu.IsInside ? CameraManager.Instance.IVACameraActiveKerbal : null;
			return eyes == null || eyes.InPart == null || eyes.InPart.vessel != vessel ? null : eyes.protoCrewMember;
		}

		// ---- with FreeIva's own keys ----

		// Coming in from an EVA, FreeIva looks for a free seat for you. A freezer isn't one, as long as there's another.
		[HarmonyPatch(typeof(FreeIva.FreeIva), "FindPartWithEmptySeat")]
		static class Boarding
		{
			static void Postfix(ref Part __result)
			{
				if (!ModuleCabinDevice.IsHidden(__result)) return;
				foreach (Part part in __result.vessel.parts)
				{
					if (part.protoModuleCrew.Count >= part.CrewCapacity || ModuleCabinDevice.IsHidden(part)) continue;
					__result = part;
					return;
				}
			}
		}

		[HarmonyPatch(typeof(KerbalIvaAddon), "MoveKerbalToSeat")]
		static class Moving
		{
			static void Prefix(ProtoCrewMember __0, InternalSeat __1)
			{
				if (__0.seat == null || __0.KerbalRef == null || __1 == null) return;
				bool isIn = ModuleCabinDevice.IsHidden(__1.internalModel.part), isOut = ModuleCabinDevice.IsHidden(__0.seat.internalModel.part);
				if (isIn && !isOut) Remember(__0, __1.internalModel.part);
				if (!isIn && !isOut) return;
				// FreeIva makes them the size for the new seat on top of the size for the old one
				Vector3 size = __0.KerbalRef.transform.localScale, was = __0.seat.kerbalScale;
				if (was.x > 0 && was.y > 0 && was.z > 0) __0.KerbalRef.transform.localScale = new Vector3(size.x / was.x, size.y / was.y, size.z / was.z);
			}
		}

		// Y while in a freezer
		[HarmonyPatch(typeof(KerbalIvaAddon), "Unbuckle")]
		static class Leaving
		{
			static bool Prefix(KerbalIvaAddon __instance)
			{
				ProtoCrewMember me = __instance.buckled ? __instance.ActiveKerbal : null;
				Part freezer = me == null || me.KerbalRef == null ? null : me.KerbalRef.InPart;
				if (!ModuleCabinDevice.IsHidden(freezer)) return true;
				ModuleCabinDevice.On(freezer).Send(me);
				return false;
			}
		}

		// Y while standing in front of one. FreeIva looks for seats in the cabin itself, this adds the one in the freezer.
		[HarmonyPatch(typeof(KerbalIvaAddon), "TargetSeats")]
		static class Entering
		{
			static void Postfix(KerbalIvaAddon __instance)
			{
				if (__instance.TargetedSeat != null || __instance.buckled || Session.Current != null || InternalCamera.Instance == null) return;
				Part cabin = FreeIva.FreeIva.CurrentPart;
				if (cabin == null || cabin.internalModel == null) return;
				Transform eye = InternalCamera.Instance.transform;
				Ray ray = new Ray(eye.position, eye.forward);
				foreach (Part child in cabin.children)
				{
					if (child.CrewCapacity == 0 || child.internalModel == null || !ModuleCabinDevice.IsHidden(child)) continue;
					Room room = Ring.RoomWith(child);
					Item item = room == null ? null : ItemOf(room, child);
					float distance;
					if (item == null || !DeviceMenu.Box(ray, item, out distance) || distance > FreeIva.Settings.MaxInteractDistance) continue;
					if (Freezers.IsBusy(child) || IsFull(child)) continue;
					InternalSeat seat = SeatIn(child, eye.position);
					if (seat == null) continue;
					__instance.TargetedSeat = seat;
					ScreenMessages.PostScreenMessage("Get in [" + FreeIva.Settings.UnbuckleKey + "]", 0.1f, ScreenMessageStyle.LOWER_CENTER);
					return;
				}
			}
		}
	}
}
