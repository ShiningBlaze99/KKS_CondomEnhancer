using System.Collections.Generic;
using UnityEngine;

namespace KKS_CondomEnhancer
{
	/// <summary>
	/// Rough body shapes for falling condoms: capsules between cf_/cm_ bones (hips, spine, head, limbs).
	/// A condom inside one is pushed out to its surface, loses the velocity going in, and slides off slowly (friction 0.8, part of gravity cancelled).
	/// </summary>
	internal static class BodyShape
	{
		private struct Part
		{
			public string from;

			public string to;

			public float radius;

			public float forward;

			public Part(string from, string to, float radius, float forward = 0f)
			{
				this.from = from;
				this.to = to;
				this.radius = radius;
				this.forward = forward;
			}
		}

		private struct Capsule
		{
			public Transform from;

			public Transform to;

			public float radius;

			public float forward;
		}

		private static readonly Part[] parts = new Part[14]
		{
			new Part("j_hips", "j_waist02", 0.11f, 0.02f),
			new Part("j_waist01", "j_spine01", 0.1f, 0.03f),
			new Part("j_spine01", "j_spine03", 0.1f, 0.03f),
			new Part("j_spine03", "j_neck", 0.09f, 0.02f),
			new Part("j_neck", "j_head", 0.05f),
			new Part("j_head", "j_head", 0.11f, 0.02f),
			new Part("j_thigh00_L", "j_leg01_L", 0.075f),
			new Part("j_thigh00_R", "j_leg01_R", 0.075f),
			new Part("j_leg01_L", "j_leg03_L", 0.05f),
			new Part("j_leg01_R", "j_leg03_R", 0.05f),
			new Part("j_arm00_L", "j_forearm01_L", 0.04f),
			new Part("j_arm00_R", "j_forearm01_R", 0.04f),
			new Part("j_forearm01_L", "j_hand_L", 0.035f),
			new Part("j_forearm01_R", "j_hand_R", 0.035f)
		};

		private static readonly Dictionary<ChaControl, List<Capsule>> cache = new Dictionary<ChaControl, List<Capsule>>();

		private const float CondomRadius = 0.025f;

		private static List<Capsule> Capsules(ChaControl chara)
		{
			if (cache.TryGetValue(chara, out var value) && value.TrueForAll((Capsule c) => c.from != null && c.to != null))
			{
				return value;
			}
			Dictionary<string, Transform> dictionary = new Dictionary<string, Transform>();
			Transform[] componentsInChildren = chara.GetComponentsInChildren<Transform>(includeInactive: true);
			foreach (Transform transform in componentsInChildren)
			{
				if (transform.name.Length > 3 && (transform.name.StartsWith("cf_") || transform.name.StartsWith("cm_")))
				{
					string key = transform.name.Substring(3);
					if (!dictionary.ContainsKey(key))
					{
						dictionary[key] = transform;
					}
				}
			}
			value = new List<Capsule>();
			Part[] array = parts;
			for (int num = 0; num < array.Length; num++)
			{
				Part part = array[num];
				if (dictionary.TryGetValue(part.from, out var value2) && dictionary.TryGetValue(part.to, out var value3))
				{
					value.Add(new Capsule
					{
						from = value2,
						to = value3,
						radius = part.radius,
						forward = part.forward
					});
				}
			}
			cache[chara] = value;
			return value;
		}

		internal static bool Collide(Rigidbody rb)
		{
			bool flag = false;
			Vector3 vector = rb.position;
			Vector3 velocity = rb.velocity;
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
					foreach (Capsule item2 in Capsules(item))
					{
						Vector3 vector2 = item2.from.forward * item2.forward;
						Vector3 a = item2.from.position + vector2;
						Vector3 b = item2.to.position + vector2;
						Vector3 vector3 = ClosestOnSegment(a, b, vector);
						Vector3 vector4 = vector - vector3;
						float num = item2.radius * Mathf.Max(0.5f, item2.from.lossyScale.x) + 0.025f;
						float magnitude = vector4.magnitude;
						if (!(magnitude >= num))
						{
							Vector3 vector5 = ((magnitude > 1E-05f) ? (vector4 / magnitude) : Vector3.up);
							vector = vector3 + vector5 * num;
							float num2 = Vector3.Dot(velocity, vector5);
							if (num2 < 0f)
							{
								velocity -= num2 * vector5;
							}
							velocity *= 0.8f;
							velocity -= Physics.gravity * (Time.fixedDeltaTime * 0.6f);
							flag = true;
						}
					}
				}
			}
			if (flag)
			{
				rb.position = vector;
				rb.velocity = velocity;
			}
			return flag;
		}

		//Is the point on (or within margin of) a body surface
		internal static bool Near(Vector3 point, float margin)
		{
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
					foreach (Capsule capsule in Capsules(item))
					{
						Vector3 offset = capsule.from.forward * capsule.forward;
						Vector3 closest = ClosestOnSegment(capsule.from.position + offset, capsule.to.position + offset, point);
						float reach = capsule.radius * Mathf.Max(0.5f, capsule.from.lossyScale.x) + CondomRadius + margin;
						if ((point - closest).sqrMagnitude < reach * reach)
						{
							return true;
						}
					}
				}
			}
			return false;
		}

		private static Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 p)
		{
			Vector3 vector = b - a;
			float sqrMagnitude = vector.sqrMagnitude;
			if (sqrMagnitude < 1E-08f)
			{
				return a;
			}
			float num = Mathf.Clamp01(Vector3.Dot(p - a, vector) / sqrMagnitude);
			return a + vector * num;
		}

		internal static void ClearCache()
		{
			cache.Clear();
		}
	}
}
