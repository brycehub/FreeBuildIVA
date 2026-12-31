using UnityEngine;
using Keys = FreeIva.Settings;

namespace FreeBuildIVA.Builder
{
	// Moves around like FreeIva does, for the VAB and for ships without crew, where FreeIva itself can't
	public class Flyer : MonoBehaviour
	{
		const int Kerbals = 16;

		public Camera Camera;
		public bool IsTyping;
		public bool Gravity { get; private set; }
		public string Problem; // something the player should hear about
		public bool HasMoved; // since it was last put somewhere

		Rigidbody body;
		CapsuleCollider shape;
		Vector3 up = Vector3.up, wanted;
		float yaw, pitch;
		bool jump, isLooking, wasIgnoring;
		int touching, holding;
		bool isClimbing;

		public bool IsAtLadder { get; private set; }

		public static Flyer Create(Vector3 position, Vector3 forward, Vector3 up)
		{
			GameObject holder = new GameObject("InteriorBuilder flyer") { layer = Kerbals };
			Flyer flyer = holder.AddComponent<Flyer>();
			flyer.body = holder.AddComponent<Rigidbody>();
			flyer.body.useGravity = false;
			flyer.body.constraints = RigidbodyConstraints.FreezeRotation;
			flyer.body.interpolation = RigidbodyInterpolation.Interpolate;
			flyer.body.collisionDetectionMode = CollisionDetectionMode.Continuous;
			flyer.body.mass = 1;
			flyer.shape = holder.AddComponent<CapsuleCollider>();
			PhysicMaterial smooth = flyer.shape.material;
			smooth.staticFriction = smooth.dynamicFriction = smooth.bounciness = 0;
			smooth.frictionCombine = smooth.bounceCombine = PhysicMaterialCombine.Minimum;
			flyer.wasIgnoring = Physics.GetIgnoreLayerCollision(Kerbals, Kerbals);
			Physics.IgnoreLayerCollision(Kerbals, Kerbals, false);

			GameObject eye = new GameObject("InteriorBuilder camera");
			eye.transform.SetParent(holder.transform, false);
			flyer.Camera = eye.AddComponent<Camera>();
			flyer.Camera.cullingMask = 1 << Kerbals | 1 << 20;
			flyer.Camera.eventMask = 0;
			flyer.Camera.clearFlags = CameraClearFlags.SolidColor;
			flyer.Camera.backgroundColor = new Color(0.10f, 0.12f, 0.15f);
			flyer.Camera.nearClipPlane = 0.02f;
			flyer.Camera.farClipPlane = 300;
			flyer.Camera.fieldOfView = 68;
			flyer.Camera.depth = 50; // above the scene, below the game's own windows
			flyer.SetStanding(false);
			flyer.Go(position, forward, up);
			return flyer;
		}

		Camera outside;

		// The game draws a ship first and its cabins over it. For cabins you can look out of, it's the same here.
		public void LookOutside(int layer)
		{
			GameObject eye = new GameObject("InteriorBuilder outside camera");
			eye.transform.SetParent(Camera.transform, false);
			outside = eye.AddComponent<Camera>();
			outside.CopyFrom(Camera);
			outside.cullingMask = 1 << layer;
			outside.eventMask = 0;
			outside.depth = Camera.depth - 1;
			Camera.clearFlags = CameraClearFlags.Depth;
		}

		public void SetGravity(bool on)
		{
			if (on == Gravity) return;
			if (on && !HasFloor)
			{
				Problem = "There's no solid floor here, so gravity stays off";
				return;
			}
			Gravity = on;
			isCrouching = false;
			SetStanding(on);
			if (on) StandUpright();
		}

		// Not every cabin can be walked in: without a floor you'd fall forever
		bool HasFloor
		{
			get
			{
				Physics.SyncTransforms();
				return Physics.Raycast(transform.position, -up, 8, 1 << Kerbals, QueryTriggerInteraction.Ignore);
			}
		}

		// Cabins can be joined at odd angles. Whichever one you're in decides which way is down.
		public void SetUp(Vector3 newUp, Room room)
		{
			newUp.Normalize();
			// a ring takes you along when it spins, and up changes with every step
			Transform holder = room.IsRing && room.IsLive ? room.Root : null;
			if (transform.parent != holder)
			{
				transform.SetParent(holder, true);
				body.interpolation = holder == null ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
			}
			ring = room.IsRing ? room : null;
			if (ring != null && (!Gravity || Vector3.Angle(transform.up, newUp) < 60)) { up = newUp; return; } // the rest is done with every step
			if (Vector3.Angle(up, newUp) < 1) return;
			up = newUp;
			if (Gravity) StandUpright();
		}

		// Walking bumps into things, with FreeIva's own body size. Flying goes through everything, so you can't get stuck.
		void SetStanding(bool isStanding)
		{
			shape.enabled = isStanding;
			shape.radius = Keys.NoHelmetSize;
			shape.height = Keys.NoHelmetSize * (isStanding && !isCrouching ? 3 : 2);
			shape.center = new Vector3(0, -shape.height * 0.5f + shape.radius, 0);
		}

		public void Go(Vector3 position, Vector3 forward, Vector3 newUp)
		{
			up = newUp.normalized;
			transform.position = body.position = position;
			body.velocity = Vector3.zero;
			Vector3 flat = forward - up * Vector3.Dot(forward, up);
			if (flat.sqrMagnitude < 1e-4f) flat = Vector3.Cross(up, Mathf.Abs(up.x) < 0.7f ? Vector3.right : Vector3.forward);
			transform.rotation = Quaternion.LookRotation(flat, up);
			yaw = pitch = 0;
			HasMoved = false;
			Aim();
		}

		// After rolling around, back to the way kerbals sit, still looking the same way
		void StandUpright()
		{
			Vector3 look = Camera.transform.forward, flat = look - up * Vector3.Dot(look, up);
			if (flat.sqrMagnitude < 1e-3f) flat = Camera.transform.up - up * Vector3.Dot(Camera.transform.up, up);
			transform.rotation = body.rotation = Quaternion.LookRotation(flat, up);
			yaw = 0;
			pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(Vector3.Dot(look, up), -1, 1)) * Mathf.Rad2Deg, -89, 89);
		}

		void Aim()
		{
			Camera.transform.localRotation = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(pitch, Vector3.right);
		}

		bool isCrouching;

		void OnDestroy()
		{
			Physics.IgnoreLayerCollision(Kerbals, Kerbals, wasIgnoring);
			if (isLooking) Look(false);
		}

		void Look(bool on)
		{
			isLooking = on;
			Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None;
			Cursor.visible = !on;
		}

		static float Axis(KeyCode more, KeyCode less) { return (Input.GetKey(more) ? 1 : 0) - (Input.GetKey(less) ? 1 : 0); }

		void Update()
		{
			bool look = Input.GetMouseButton(1) && !IsTyping;
			if (look != isLooking) Look(look);
			if (isLooking)
			{
				float speed = 2.4f * Camera.fieldOfView / 60;
				yaw += Input.GetAxis("Mouse X") * speed;
				pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * speed, -89, 89);
			}

			wanted = Vector3.zero;
			if (!IsTyping)
			{
				if (GameSettings.MODIFIER_KEY.GetKey(true) && Input.GetKeyDown(Keys.ToggleGravityKey))
				{
					SetGravity(!Gravity);
				}
				wanted = new Vector3(Axis(Keys.RightKey, Keys.LeftKey), Axis(Keys.UpKey, Keys.DownKey), Axis(Keys.ForwardKey, Keys.BackwardKey));
				if (Input.GetKey(Keys.JumpKey) && !Gravity) wanted.y = 1;
				if (Input.GetKeyDown(Keys.JumpKey) && Gravity) jump = true;
				if (wanted.sqrMagnitude > 1) wanted.Normalize();

				float turn = Axis(Keys.RollCCWKey, Keys.RollCWKey);
				if (turn != 0 && !Gravity)
				{
					// roll turns the whole body, so that up stays up afterwards
					Quaternion spin = Quaternion.AngleAxis(turn * Keys.RollSpeed * Time.unscaledDeltaTime, Camera.transform.forward);
					Quaternion eye = spin * Camera.transform.rotation;
					transform.rotation = body.rotation = Quaternion.LookRotation(eye * Vector3.forward, eye * Vector3.up);
					yaw = pitch = 0;
				}
			}
			if (isLooking || wanted != Vector3.zero) HasMoved = true;
			if (Gravity && !IsTyping && Input.GetKeyDown(Keys.CrouchKey)) { isCrouching = !isCrouching; SetStanding(true); }
			// eyes sit a little higher when standing, like in FreeIva
			float eyes = Mathf.MoveTowards(Camera.transform.localPosition.y, Gravity ? Keys.NoHelmetSize * 0.8f : 0, 0.75f * Time.unscaledDeltaTime);
			Camera.transform.localPosition = new Vector3(0, eyes, 0);
			if (outside != null) outside.fieldOfView = Camera.fieldOfView;
			Aim();
		}

		// Walking along a ring, the floor comes up in front of you. You stay upright on it, and keep looking at the same height.
		void FollowRing()
		{
			if (ring == null || ring.Model == null || !Gravity) return;
			Vector3 now = ring.Root.rotation * ring.UpAt(ring.Root.InverseTransformPoint(transform.position));
			if (Vector3.Angle(transform.up, now) > 60) return;
			Quaternion turn = Quaternion.FromToRotation(transform.up, now);
			body.rotation = turn * transform.rotation;
			body.velocity = turn * body.velocity;
			up = now;
		}

		Room ring;

		void FixedUpdate()
		{
			FollowRing();
			float step = Time.fixedDeltaTime;
			IsAtLadder = Gravity && holding > 0;
			// the same as FreeIva: up or down grabs hold, jumping lets go
			if (!IsAtLadder || jump) isClimbing = false; else if (wanted.y != 0) isClimbing = true;
			if (isClimbing)
			{
				Vector3 forward = Quaternion.AngleAxis(yaw, transform.up) * transform.forward, side = Vector3.Cross(transform.up, forward);
				Vector3 goal = forward * wanted.z * Keys.ForwardSpeed + side * wanted.x * Keys.HorizontalSpeed + transform.up * wanted.y * Keys.VerticalSpeed;
				body.velocity = Vector3.MoveTowards(body.velocity, goal, 10 * step);
			}
			else if (Gravity)
			{
				Vector3 forward = Quaternion.AngleAxis(yaw, transform.up) * transform.forward, side = Vector3.Cross(transform.up, forward);
				Vector3 goal = (forward * wanted.z + side * wanted.x) * Settings.FlySpeed;
				Vector3 fall = Vector3.Project(body.velocity, transform.up);
				Vector3 along = Vector3.MoveTowards(body.velocity - fall, goal, 8 * step);
				fall -= transform.up * 4f * step;
				if (jump && touching > 0) fall = transform.up * Keys.JumpForce;
				body.velocity = along + fall;
			}
			else
			{
				Vector3 goal = Camera.transform.rotation * wanted * Settings.FlySpeed;
				body.velocity = Vector3.MoveTowards(body.velocity, goal, 10 * step);
			}
			jump = false;
			touching = 0;
			holding = 0;
		}

		void OnCollisionStay(Collision collision) { ++touching; }
		void OnTriggerStay(Collider other) { if (other.CompareTag("Ladder")) ++holding; }
	}
}
