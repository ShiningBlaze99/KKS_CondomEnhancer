using System.Collections.Generic;
using UnityEngine;

namespace KKS_CondomEnhancer
{
	/// <summary>
	/// A kept condom.
	/// - Shot within 0.3 m of a character bone (still on someone): sticks to that bone (kinematic) while the insertion goes on,
	///   and comes off when a Loop animation starts, the bone is hidden, or the position/location changes.
	/// - Falling: Unity physics plus BodyShape (capsules on the bodies, since the characters have few colliders),
	///   then frozen in place once at rest (lifted 0.02 m), or put on the floor if it falls 0.5 m below the characters' feet.
	/// - The game's touch check (ObiCtrl.GomuAwake) wakes it up when someone touches it.
	/// </summary>
	internal class KeptCondom : MonoBehaviour
	{
		internal float floorY;

		private Rigidbody rb;

		private bool frozen;

		private float restTime;

		private Transform carrier;

		private Vector3 localPos;

		private Quaternion localRot;

		private const float OnBodyDistance = 0.3f;

		private readonly HashSet<Collider> loggedColliders = new HashSet<Collider>();

		private const float LandedLift = 0.02f;

		internal GomuCollision Gomu { get; private set; }

		//All kept condoms: they don't collide with each other (no piling up), and spread out when they land on the same spot
		private static readonly List<KeptCondom> all = new List<KeptCondom>();

		private Collider[] colliders;

		private void Awake()
		{
			rb = GetComponent<Rigidbody>();
			Gomu = GetComponent<GomuCollision>();
			colliders = GetComponentsInChildren<Collider>(true);
			all.RemoveAll((KeptCondom k) => k == null);
			foreach (KeptCondom other in all)
			{
				IgnoreEachOther(other);
			}
			all.Add(this);
			if (rb == null)
			{
				frozen = true;
				return;
			}
			float distance;
			Transform transform = NearestBone(base.transform.position, out distance);
			if (transform != null && distance < 0.3f && !CondomKeeper.PositionChanging && !CondomKeeper.WasDroppedOff(base.gameObject))
			{
				Stick(transform);
			}
			else
			{
				Plugin.Verbose($"Keep Used Condoms: the condom isn't on a body (nearest bone {transform?.name} at {distance:0.00})");
			}
		}

		private void OnDestroy()
		{
			all.Remove(this);
		}

		private void IgnoreEachOther(KeptCondom other)
		{
			if (other.colliders == null)
			{
				return;
			}
			foreach (Collider a in colliders)
			{
				foreach (Collider b in other.colliders)
				{
					if (a != null && b != null)
					{
						Physics.IgnoreCollision(a, b, true);
					}
				}
			}
		}

		//Taken off when pulling out: a small random push sideways, so condoms dropped from the same spot don't all land in one place
		internal void PushAside()
		{
			if (rb == null || rb.isKinematic)
			{
				return;
			}
			Vector2 dir = Random.insideUnitCircle.normalized * Random.Range(0.15f, 0.35f);
			rb.velocity += new Vector3(dir.x, 0f, dir.y);
		}

		private const float SpreadDistance = 0.09f;

		/// <summary>
		/// On landing, if another resting condom already lies there (they pass through each other), move over to a free spot nearby,
		/// trying further and further out in random directions; the height stays (CheckSupport makes it fall if there is no floor there)
		/// </summary>
		private void Spread()
		{
			float need = IsLong ? 0.12f : SpreadDistance;
			Vector3 start = base.transform.position;
			if (Free(Middle(), need))
			{
				return;
			}
			float angle0 = Random.Range(0f, 360f);
			for (float radius = 0.06f; radius <= 0.42f; radius += 0.04f)
			{
				for (int i = 0; i < 8; i++)
				{
					Quaternion turn = Quaternion.Euler(0f, angle0 + i * 45f + radius * 100f, 0f);
					Vector3 offset = turn * Vector3.forward * radius;
					base.transform.position = start + offset;
					if (Free(Middle(), need))
					{
						Plugin.Verbose($"Keep Used Condoms: another condom lies there, moved {radius:0.00} m aside");
						return;
					}
				}
			}
			base.transform.position = start;
		}

		private bool Free(Vector3 middle, float need)
		{
			foreach (KeptCondom other in all)
			{
				if (other == null || other == this || !other.frozen)
				{
					continue;
				}
				Vector3 d = other.Middle() - middle;
				if (Mathf.Abs(d.y) < 0.15f && new Vector2(d.x, d.z).magnitude < need)
				{
					return false;
				}
			}
			return true;
		}

		internal void SetTouched(bool touched)
		{
			if (!frozen && carrier == null && touched && rb != null && rb.IsSleeping())
			{
				rb.WakeUp();
			}
		}

		private void Stick(Transform bone)
		{
			carrier = bone;
			localPos = bone.InverseTransformPoint(base.transform.position);
			localRot = Quaternion.Inverse(bone.rotation) * base.transform.rotation;
			rb.isKinematic = true;
			Plugin.Verbose("Keep Used Condoms: the condom sticks to " + bone.name);
		}

		private void LateUpdate()
		{
			if (frozen || carrier == null)
			{
				return;
			}
			if (!carrier.gameObject.activeInHierarchy)
			{
				KnockOff(Vector3.zero);
				return;
			}
			string text = Plugin.flags?.nowAnimStateName;
			if (text != null && text.Contains("Loop"))
			{
				KnockOff(Vector3.zero);
			}
		}

		internal void ReleaseFromBody()
		{
			if (!frozen && carrier != null)
			{
				KnockOff(Vector3.zero);
			}
		}

		private void KnockOff(Vector3 velocity)
		{
			carrier = null;
			restTime = 0f;
			rb.isKinematic = false;
			rb.useGravity = true;
			rb.velocity = velocity;
			rb.angularVelocity = Vector3.zero;
			rb.WakeUp();
			Plugin.Verbose($"Keep Used Condoms: came off the body at {base.transform.position}");
		}

		private void OnCollisionEnter(Collision collision)
		{
			Collider collider = collision?.collider;
			if (collider != null && loggedColliders.Add(collider))
			{
				Plugin.Verbose($"Keep Used Condoms: touched {Path(collider.transform)} (layer {collider.gameObject.layer}, trigger {collider.isTrigger})");
			}
		}

		private static string Path(Transform t)
		{
			string text = t.name;
			for (int i = 0; i < 4; i++)
			{
				if (!(t.parent != null))
				{
					break;
				}
				t = t.parent;
				text = t.name + "/" + text;
			}
			return text;
		}

		private static Transform NearestBone(Vector3 pos, out float distance)
		{
			Transform transform = null;
			float num = float.MaxValue;
			List<ChaControl>[] array = new List<ChaControl>[2]
			{
				Plugin.lstFemale,
				Plugin.lstMale
			};
			foreach (List<ChaControl> list in array)
			{
				if (list == null)
				{
					continue;
				}
				foreach (ChaControl item in list)
				{
					if (item == null || !item.visibleAll)
					{
						continue;
					}
					Transform[] componentsInChildren = item.GetComponentsInChildren<Transform>();
					foreach (Transform transform2 in componentsInChildren)
					{
						if (transform2.name.StartsWith("cf_j_") || transform2.name.StartsWith("cf_s_") || transform2.name.StartsWith("cm_j_") || transform2.name.StartsWith("cm_s_"))
						{
							float sqrMagnitude = (transform2.position - pos).sqrMagnitude;
							if (sqrMagnitude < num)
							{
								num = sqrMagnitude;
								transform = transform2;
							}
						}
					}
				}
			}
			distance = ((transform != null) ? Mathf.Sqrt(num) : float.MaxValue);
			return transform;
		}

		private float nextSupportCheck;

		private const float SupportCheckInterval = 0.3f;

		/// <summary>
		/// A condom that came to rest on something (a leg, a cushion...) is frozen there; when that thing moves away it would float.
		/// So a frozen condom above the floor checks every 0.3 s that something still holds it up (a collider just under it, or a body),
		/// and falls again if not.
		/// </summary>
		private void CheckSupport()
		{
			if (Time.time < nextSupportCheck)
			{
				return;
			}
			nextSupportCheck = Time.time + SupportCheckInterval;
			float lowest = LowestPoint();
			if (lowest == float.MaxValue || lowest <= floorY + 0.05f)
			{
				return;
			}
			if (BodyShape.Near(base.transform.position, 0.03f) || ColliderUnder() || OnMapSurface())
			{
				return;
			}
			Plugin.Verbose($"Keep Used Condoms: nothing holds the condom at {base.transform.position} any more, it falls again");
			frozen = false;
			restTime = 0f;
			rb.isKinematic = false;
			rb.useGravity = true;
			rb.velocity = Vector3.zero;
			rb.angularVelocity = Vector3.zero;
			foreach (MonoBehaviour behaviour in GetComponents<MonoBehaviour>())
			{
				if (behaviour != null && behaviour.GetType().Name == "DynamicBone")
				{
					behaviour.enabled = true;
				}
			}
			rb.WakeUp();
		}

		private bool ColliderUnder()
		{
			Collider[] own = GetComponentsInChildren<Collider>(true);
			foreach (Collider collider in own)
			{
				if (collider == null || collider.isTrigger || !collider.enabled)
				{
					continue;
				}
				Bounds bounds = collider.bounds;
				Vector3 center = bounds.center + Vector3.down * 0.03f;
				Vector3 half = bounds.extents + new Vector3(0.01f, 0.02f, 0.01f);
				foreach (Collider hit in Physics.OverlapBox(center, half, Quaternion.identity, Physics.AllLayers, QueryTriggerInteraction.Ignore))
				{
					//Other condoms don't hold it up (they pass through each other)
					if (hit != null && System.Array.IndexOf(own, hit) < 0 && hit.GetComponentInParent<KeptCondom>() == null)
					{
						return true;
					}
				}
			}
			return false;
		}

		private void FixedUpdate()
		{
			if (frozen && rb != null && carrier == null)
			{
				CheckSupport();
				return;
			}
			if (frozen || rb == null || carrier != null || rb.isKinematic)
			{
				return;
			}
			if (BodyShape.Collide(rb))
			{
				rb.WakeUp();
				restTime = 0f;
			}
			else if (base.transform.position.y < floorY - 0.5f)
			{
				Vector3 position = base.transform.position;
				position.y = floorY;
				base.transform.position = position;
				LiftAboveFloor();
				Freeze();
			}
			else if (rb.IsSleeping() || rb.velocity.sqrMagnitude < 0.0025f)
			{
				restTime += Time.fixedDeltaTime;
				if (restTime > 0.5f)
				{
					Freeze();
				}
			}
			else
			{
				restTime = 0f;
			}
		}

		//Put on the floor after falling through: the whole model above it, not just its origin (the filled model is long and its origin is at the opening)
		private void LiftAboveFloor()
		{
			float lowest = LowestPoint();
			if (lowest != float.MaxValue && lowest < floorY)
			{
				base.transform.position += Vector3.up * (floorY - lowest);
			}
		}

		//The filled model (p_gomu_tobi_a) is long and can come to rest standing on its opening: lay it down when it stops more upright than this
		private const float MaxRestTilt = 45f;

		private bool IsLong => base.name.StartsWith("p_gomu_tobi_a");

		private void LayDown()
		{
			Vector3 axis = base.transform.forward;
			if (Vector3.Angle(axis, Vector3.up) > 90f - MaxRestTilt && Vector3.Angle(axis, Vector3.down) > 90f - MaxRestTilt)
			{
				return;
			}
			float before = LowestPoint();
			Vector3 flat = Vector3.ProjectOnPlane(axis, Vector3.up);
			if (flat.sqrMagnitude < 1e-4f)
			{
				flat = Vector3.ProjectOnPlane(base.transform.up, Vector3.up);
			}
			if (flat.sqrMagnitude < 1e-4f)
			{
				flat = Vector3.forward;
			}
			//Turn it over around its middle so it lies flat, then put its lowest point back where it was
			Vector3 middle = Middle();
			Quaternion turn = Quaternion.FromToRotation(axis, flat.normalized);
			base.transform.rotation = turn * base.transform.rotation;
			base.transform.position = middle + turn * (base.transform.position - middle);
			float after = LowestPoint();
			if (before != float.MaxValue && after != float.MaxValue)
			{
				base.transform.position += Vector3.up * (before - after);
			}
			Plugin.Verbose($"Keep Used Condoms: a filled condom came to rest standing up, laid it down at {base.transform.position}");
		}

		/// <summary>
		/// A used condom lying on the floor is limp, not straight: once it rests, stop its DynamicBone (which keeps pulling it back
		/// to its straight shape) and curve it along the floor, turning each joint (j_gomu_02..04) a bit around the vertical,
		/// all the same way, so it stays flat on the floor. Random amount and side for each condom.
		/// </summary>
		private void Bend()
		{
			foreach (MonoBehaviour behaviour in GetComponents<MonoBehaviour>())
			{
				if (behaviour != null && behaviour.GetType().Name == "DynamicBone")
				{
					behaviour.enabled = false;
				}
			}
			float side = (Random.value < 0.5f) ? -1f : 1f;
			int bent = 0;
			foreach (string name in new string[3] { "j_gomu_02", "j_gomu_03", "j_gomu_04" })
			{
				Transform joint = FindDeep(base.transform, name);
				if (joint != null)
				{
					float angle = side * Random.Range(32f, 48f);
					joint.rotation = Quaternion.AngleAxis(angle, Vector3.up) * joint.rotation;
					bent++;
				}
			}
			Plugin.Verbose($"Keep Used Condoms: bent a filled condom ({bent} joints)");
		}

		private static Transform FindDeep(Transform parent, string name)
		{
			foreach (Transform child in parent.GetComponentsInChildren<Transform>(true))
			{
				if (child.name == name)
				{
					return child;
				}
			}
			return null;
		}

		private Vector3 Middle()
		{
			BoxCollider box = GetComponent<BoxCollider>();
			return (box != null) ? base.transform.TransformPoint(box.center) : base.transform.position;
		}

		//From the box collider when there is one (a skinned mesh's bounds only update when it's drawn), else from the renderers
		private float LowestPoint()
		{
			float lowest = float.MaxValue;
			BoxCollider box = GetComponent<BoxCollider>();
			if (box != null && IsLong)
			{
				Vector3 half = box.size * 0.5f;
				for (int i = 0; i < 8; i++)
				{
					Vector3 corner = box.center + new Vector3((i & 1) == 0 ? -half.x : half.x, (i & 2) == 0 ? -half.y : half.y, (i & 4) == 0 ? -half.z : half.z);
					lowest = Mathf.Min(lowest, base.transform.TransformPoint(corner).y);
				}
				return lowest;
			}
			foreach (Renderer renderer in GetComponentsInChildren<Renderer>())
			{
				if (renderer != null && renderer.enabled)
				{
					lowest = Mathf.Min(lowest, renderer.bounds.min.y);
				}
			}
			return lowest;
		}

		/// <summary>
		/// Onto the visible surface under it (the surface map): the game's floor plane lies a little inside beds, and goes on in the air
		/// past their edges
		/// </summary>
		private bool SnapToMap()
		{
			Vector3 pos = base.transform.position;
			if (!MapSurfaces.HeightAt(pos.x, pos.z, out float h))
			{
				return false;
			}
			float lowest = LowestPoint();
			if (lowest == float.MaxValue || Mathf.Abs(h - lowest) > 1.5f || BodyShape.Near(pos, 0.03f))
			{
				return false;
			}
			base.transform.position += Vector3.up * (h - lowest + 0.005f);
			return true;
		}

		private bool OnMapSurface()
		{
			Vector3 pos = base.transform.position;
			if (!MapSurfaces.HeightAt(pos.x, pos.z, out float h))
			{
				return false;
			}
			float lowest = LowestPoint();
			return lowest != float.MaxValue && lowest - h < 0.05f && lowest - h > -0.05f;
		}

		private void Freeze()
		{
			frozen = true;
			rb.velocity = Vector3.zero;
			rb.angularVelocity = Vector3.zero;
			rb.isKinematic = true;
			if (IsLong)
			{
				LayDown();
				Bend();
			}
			Spread();
			if (!SnapToMap())
			{
				base.transform.position += Vector3.up * 0.02f;
			}
			Plugin.Verbose($"Keep Used Condoms: a condom came to rest at {base.transform.position}");
		}
	}
}
