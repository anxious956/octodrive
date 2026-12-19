// Turns a car's wheels as it rolls and points the front ones where it steers.
using System.Collections.Generic;
using UnityEngine;

namespace OctoDrive
{
    public class WheelRig : MonoBehaviour
    {
        readonly List<Transform> steers = new List<Transform>(), spins = new List<Transform>();
        readonly List<bool> front = new List<bool>();
        float radius = 0.35f, angle;

        public void Add(Transform steer, Transform spin, float r, bool isFront)
        {
            steers.Add(steer); spins.Add(spin); front.Add(isFront); radius = r;
        }

        /// <summary>speed in m/s; steer in radians, positive to the left as in the simulator.</summary>
        public void Drive(float speed, float steer, float dt)
        {
            angle = Mathf.Repeat(angle + speed * dt / radius * Mathf.Rad2Deg, 360f);
            for (int i = 0; i < spins.Count; i++)
            {
                spins[i].localRotation = Quaternion.Euler(angle, 0f, 0f);
                steers[i].localRotation = front[i] ? Quaternion.Euler(0f, -steer * Mathf.Rad2Deg, 0f) : Quaternion.identity;
            }
        }
    }
}
