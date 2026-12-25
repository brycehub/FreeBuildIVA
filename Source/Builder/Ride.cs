using System.Collections.Generic;
using FreeIva;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Something that takes kerbals up and down
	public abstract class Ride : MonoBehaviour
	{
		protected const int Kerbals = 16;

		// The one the player can use right now, for the hint at the bottom of the screen
		public static Ride InReach { get; private set; }

		protected Room room;

		public abstract string Hint { get; } // what the key does right now
		public abstract void Toggle();
		protected abstract bool IsNear(Vector3 at, Vector3 look); // in the cabin's own space

		protected static KeyCode Key { get { return FreeIva.Settings.OpenHatchKey; } }

		// Whoever moves around in here: FreeIva's kerbal, or the one in the hangar
		protected static bool Walker(out Rigidbody body, out CapsuleCollider shape, out Camera eyes, out bool isStanding)
		{
			body = null;
			shape = null;
			eyes = null;
			isStanding = false;
			Flyer flyer = Session.Current == null ? null : Session.Current.Flyer;
			if (flyer != null)
			{
				body = flyer.GetComponent<Rigidbody>();
				shape = flyer.GetComponent<CapsuleCollider>();
				eyes = flyer.Camera;
				isStanding = flyer.Gravity;
				return true;
			}
			KerbalIvaAddon addon = HighLogic.LoadedSceneIsFlight ? KerbalIvaAddon.Instance : null;
			if (addon == null || addon.buckled || addon.KerbalIva == null || !addon.KerbalIva.gameObject.activeInHierarchy) return false;
			body = addon.KerbalIva.KerbalRigidbody;
			shape = addon.KerbalIva.KerbalCollider;
			eyes = InternalCamera.Instance == null ? null : InternalCamera.Instance.GetComponent<Camera>();
			isStanding = addon.KerbalIva.UseRelativeMovement();
			return body != null && shape != null && eyes != null;
		}

		// The same key opens doors: then the door comes first
		bool IsLookingAtDoor()
		{
			if (Session.Current != null && Session.Current.Flyer != null) return Session.Current.IsAtDoor;
			InternalModuleFreeIva module = InternalModuleFreeIva.GetForModel(room.Model);
			if (module == null) return false;
			foreach (FreeIvaHatch hatch in module.Hatches) if (IsTarget(hatch) || IsTarget(hatch.ConnectedHatch)) return true;
			return false;
		}

		static bool IsTarget(FreeIvaHatch hatch)
		{
			if (hatch == null || !hatch.enabled || !hatch.gameObject.activeInHierarchy) return false;
			float nearest = FreeIva.Settings.MaxInteractDistance;
			if (hatch.HandleTransforms == null || hatch.HandleTransforms.Length == 0) return KerbalIvaAddon.Instance.IsTargeted(hatch.transform, hatch.transform.position, ref nearest);
			foreach (Transform handle in hatch.HandleTransforms) if (handle != null && KerbalIvaAddon.Instance.IsTargeted(hatch.transform, handle.position, ref nearest)) return true;
			return false;
		}

		// Takes whoever stands on the plate along by this much. Returns false if someone underneath is in the way.
		// "loose" is how far over the edge still counts; "keepIn" pulls them to the middle, to fit through a hole.
		protected bool Carry(Bounds plate, float step, float loose, float keepIn = float.MaxValue)
		{
			Rigidbody body;
			CapsuleCollider shape;
			Camera eyes;
			bool isStanding;
			if (!Walker(out body, out shape, out eyes, out isStanding) || !shape.enabled) return true;
			Vector3 feet = room.Root.InverseTransformPoint(shape.transform.TransformPoint(shape.center - Vector3.up * shape.height / 2)), head = room.Root.InverseTransformPoint(shape.transform.TransformPoint(shape.center + Vector3.up * shape.height / 2));
			float across = Mathf.Abs(feet.x - plate.center.x) - plate.extents.x, along = Mathf.Abs(feet.z - plate.center.z) - plate.extents.z;
			float highest = Mathf.Max(feet.y, head.y);
			if (isStanding && across < loose && along < loose && feet.y - plate.max.y > -0.08f && feet.y - plate.max.y < 0.15f)
			{
				Vector3 move = Vector3.up * step;
				Vector2 off = new Vector2(feet.x - plate.center.x, feet.z - plate.center.z);
				if (off.magnitude > keepIn)
				{
					Vector2 back = off.normalized * Mathf.Min(off.magnitude - keepIn, 0.8f * Time.fixedDeltaTime);
					move -= new Vector3(back.x, 0, back.y);
				}
				move = room.Root.TransformVector(move);
				body.position += move;
				body.transform.position += move;
				return true;
			}
			if (step > 0 && !isStanding && across < shape.radius && along < shape.radius)
			{
				// floating above it: it pushes them along
				Vector3 middle = room.Root.InverseTransformPoint(shape.transform.TransformPoint(shape.center));
				float lowest = Mathf.Min(middle.y - shape.radius, Mathf.Min(feet.y, head.y));
				if (middle.y > plate.min.y && lowest < plate.max.y + step)
				{
					Vector3 push = Vector3.up * (plate.max.y + step - lowest);
					Vector2 off = new Vector2(middle.x - plate.center.x, middle.z - plate.center.z);
					if (off.magnitude > keepIn)
					{
						Vector2 back = off.normalized * Mathf.Min(off.magnitude - keepIn, 0.8f * Time.fixedDeltaTime);
						push -= new Vector3(back.x, 0, back.y);
					}
					push = room.Root.TransformVector(push);
					body.position += push;
					body.transform.position += push;
				}
				return true;
			}
			return !(step < 0 && across < shape.radius && along < shape.radius && highest < plate.min.y + 0.05f && highest > plate.min.y - 0.05f);
		}

		// Whether someone is on it
		protected bool HasRider(Bounds plate, float loose)
		{
			Rigidbody body;
			CapsuleCollider shape;
			Camera eyes;
			bool isStanding;
			if (!Walker(out body, out shape, out eyes, out isStanding)) return false;
			Vector3 feet = room.Root.InverseTransformPoint(shape.transform.TransformPoint(shape.center - Vector3.up * shape.height / 2));
			return Mathf.Abs(feet.x - plate.center.x) < plate.extents.x + loose && Mathf.Abs(feet.z - plate.center.z) < plate.extents.z + loose && feet.y - plate.max.y > -0.1f && feet.y - plate.max.y < 0.6f;
		}

		// Where the player's eyes are, in the cabin's own space
		protected bool Eyes(out Vector3 at, out Vector3 look)
		{
			Rigidbody body;
			CapsuleCollider shape;
			Camera eyes;
			bool isStanding;
			at = look = Vector3.zero;
			if (!Walker(out body, out shape, out eyes, out isStanding)) return false;
			at = room.Root.InverseTransformPoint(eyes.transform.position);
			look = room.Root.InverseTransformDirection(eyes.transform.forward);
			return true;
		}

		protected virtual void Update()
		{
			Vector3 at, look;
			if (!Eyes(out at, out look) || !IsNear(at, look) || (!room.IsBelow(room.Root.TransformPoint(at)) && IsLookingAtDoor())) { if (InReach == this) InReach = null; return; }
			InReach = this;
			if (Session.Current == null)
			{
				string text = Hint;
				ScreenMessages.PostScreenMessage(char.ToUpperInvariant(text[0]) + text.Substring(1) + " [" + Key + "]", 0.1f, ScreenMessageStyle.LOWER_CENTER);
			}
			else if (Session.Current.IsTypingNow) return;
			if (Input.GetKeyDown(Key) && !Typing.IsOn) Toggle();
		}

		protected virtual void OnDisable() { if (InReach == this) InReach = null; }
	}
}
