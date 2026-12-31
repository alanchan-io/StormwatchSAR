using Stormwatch.Core;
using Stormwatch.World;
using UnityEngine;

namespace Stormwatch.Sim
{
    /// <summary>
    /// 9-point Archimedes buoyancy + hydrodynamic marine vessel physics on Unity Rigidbody.
    /// - 9 hull buoyancy probes driven by the exact same Gerstner wave function as the ocean shader
    ///   (heave, pitch, roll, wave slams, bow spray)
    /// - Hydrodynamic thrust, quadratic drag, keel lateral grip, flow-dependent rudder + heel into turns
    /// - Shoreline grounding probes + solid colliders (islands, boulders, pier, lighthouse, buoys, freighter)
    ///   feed collision hull damage, camera shake and impact audio
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class VesselPhysics : MonoBehaviour
    {
        public float Throttle { get; private set; }     // -0.55 .. 1.32
        public float Rudder { get; private set; }       // -1 .. 1
        public float ForwardSpeed { get; private set; } // m/s
        public float SpeedKnots => ForwardSpeed * 1.94384f;
        public float HullIntegrity { get; private set; } = 100f;
        public float CurrentDepth { get; private set; } = 18f;
        public float PitchDeg { get; private set; }
        public float RollDeg { get; private set; }
        public float HeadingDeg => Mathf.Repeat(transform.eulerAngles.y, 360f);
        public float LastSlamStrength { get; private set; }
        public float LastImpactStrength { get; private set; }
        public bool Grounded { get; private set; }

        private Rigidbody _rb;
        private RescueVessel _vessel;
        private MaritimeAudio _audio;
        private float _slamCooldown;
        private float _impactCooldown;
        private float _prevBowVy;
        private float _groundCooldown;

        // 9 hull buoyancy probes (local space, bow = +Z)
        private static readonly Vector3[] Probes = new Vector3[]
        {
            new Vector3(0f,    -0.42f,  6.4f),   // bow stem
            new Vector3(-1.35f, -0.35f, 4.9f),
            new Vector3( 1.35f, -0.35f, 4.9f),
            new Vector3(-2.05f, -0.45f, 0.0f),
            new Vector3( 2.05f, -0.45f, 0.0f),
            new Vector3( 0f,    -0.48f, 0.0f),   // midship keel
            new Vector3(-1.85f, -0.40f, -5.0f),
            new Vector3( 1.85f, -0.40f, -5.0f),
            new Vector3(0f,    -0.42f, -6.5f),   // stern transom
        };

        // Hull grounding contact points (local space)
        private static readonly Vector3[] GroundProbes = new Vector3[]
        {
            new Vector3(0f, -0.55f, 7.4f),
            new Vector3(-2.15f, -0.35f, 1.0f),
            new Vector3(2.15f, -0.35f, 1.0f),
            new Vector3(-1.9f, -0.35f, -5.5f),
            new Vector3(1.9f, -0.35f, -5.5f),
            new Vector3(0f, -0.55f, -7.0f),
        };

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.mass = 18.5f;
            _rb.linearDamping = 0.06f;
            _rb.angularDamping = 0.42f;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.centerOfMass = new Vector3(0f, -0.92f, -0.22f); // low ballast keel for realistic stability
            _rb.constraints = RigidbodyConstraints.None;
            _rb.maxAngularVelocity = 3.2f;
            // Parked as kinematic while the Home landing page is shown (no world built yet) so gravity cannot drop the ship.
            _rb.isKinematic = true;
            _rb.useGravity = false;

            // Smooth capsule hull collider with slick marine physics material so grounding slides & glances realistically
            var col = gameObject.AddComponent<CapsuleCollider>();
            col.direction = 2; // Z axis
            col.radius = 2.1f;
            col.height = 14.4f;
            col.center = new Vector3(0f, 0.28f, 0.55f);
            var pm = new PhysicsMaterial("SarHullSlick")
            {
                dynamicFriction = 0.05f,
                staticFriction = 0.05f,
                bounciness = 0.18f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounceCombine = PhysicsMaterialCombine.Maximum
            };
            col.material = pm;

            _vessel = GetComponent<RescueVessel>();
        }

        public void SetAudio(MaritimeAudio audio)
        {
            _audio = audio;
        }

        public void ResetToSpawn()
        {
            Vector3 pos = new Vector3(ArchipelagoWorld.ActiveSpawnPos.x, 0.6f, ArchipelagoWorld.ActiveSpawnPos.y);
            Quaternion rot = Quaternion.Euler(0f, ArchipelagoWorld.ActiveSpawnYawDeg, 0f);
            // IMPORTANT: teleport the physics body itself (not only Transform) and sync immediately.
            // Setting Transform.position alone leaves the Rigidbody at its old/fallen position when autoSyncTransforms is off,
            // which previously catapulted the vessel up from below the seabed and destroyed it instantly on entering a map.
            _rb.isKinematic = true;
            _rb.interpolation = RigidbodyInterpolation.None;
            _rb.position = pos;
            _rb.rotation = rot;
            transform.SetPositionAndRotation(pos, rot);
            Physics.SyncTransforms();
            _rb.isKinematic = false;
            _rb.useGravity = true;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            _rb.WakeUp();
            Throttle = 0f;
            Rudder = 0f;
            ForwardSpeed = 0f;
            HullIntegrity = 100f;
            LastSlamStrength = 0f;
            LastImpactStrength = 0f;
            _prevBowVy = 0f;
            _slamCooldown = 0.5f;
            _impactCooldown = 0.5f;
            _groundCooldown = 0.4f;
            Grounded = false;
        }

        public void SimulateStep(float simTime, float fdt, WeatherPreset preset, bool playerControl, bool boost)
        {
            LastSlamStrength = Mathf.Max(0f, LastSlamStrength - fdt * 2.5f);
            LastImpactStrength = Mathf.Max(0f, LastImpactStrength - fdt * 3.0f);
            if (_slamCooldown > 0f) _slamCooldown -= fdt;
            if (_impactCooldown > 0f) _impactCooldown -= fdt;
            if (_groundCooldown > 0f) _groundCooldown -= fdt;

            // 1. Controls & engine telegraph spooling
            float targetThrottle = playerControl ? GameInput.ThrottleAxis() : 0f;
            if (targetThrottle > 0f && boost) targetThrottle = 1.32f;
            if (targetThrottle < 0f) targetThrottle *= 0.58f;
            Throttle = NoiseMath.Damp(Throttle, targetThrottle, 1.9f, fdt);

            float targetRudder = playerControl ? GameInput.RudderAxis() : 0f;
            Rudder = NoiseMath.Damp(Rudder, targetRudder, 4.4f, fdt);

            // Searchlight Q/E yaw
            if (playerControl && _vessel != null)
            {
                float slYaw = GameInput.SearchlightYawAxis();
                if (Mathf.Abs(slYaw) > 0.01f)
                    _vessel.SearchlightYawDeg = Mathf.Clamp(_vessel.SearchlightYawDeg + slYaw * 78f * fdt, -75f, 75f);
            }

            // 2. 9-point Archimedes buoyancy + wave-pattern heave damping
            int submergedCount = 0;
            float subSum = 0f;
            for (int i = 0; i < Probes.Length; i++)
            {
                Vector3 wp = transform.TransformPoint(Probes[i]);
                float d = ArchipelagoWorld.GetWaterDepth(wp.x, wp.z);
                OceanMath.SampleWave(wp.x, wp.z, simTime, preset.WaveScale, preset.WaveSpeedScale, d, out float waveY, out _);

                float sub = waveY - wp.y;
                if (sub > 0f)
                {
                    submergedCount++;
                    float clampedSub = Mathf.Min(sub, 3.6f);
                    subSum += clampedSub;
                    // Upward hydrostatic spring (tuned so equilibrium draft matches hull waterline)
                    float buoyForce = (clampedSub * 30.0f + clampedSub * clampedSub * 2.2f);
                    // Hydrodynamic vertical damping relative to local water particle motion
                    Vector3 ptVel = _rb.GetPointVelocity(wp);
                    float dampForce = -ptVel.y * 9.5f;
                    // Soft water drags hull laterally in waves
                    _rb.AddForceAtPosition(Vector3.up * (buoyForce + dampForce), wp, ForceMode.Force);
                    _rb.AddForce(-new Vector3(ptVel.x, 0f, ptVel.z) * 1.35f, ForceMode.Force);
                }
            }

            // Self-righting stability torque (metacentric restoring moment) + angular damping
            Vector3 up = transform.up;
            Vector3 rightAxis = Vector3.Cross(up, Vector3.up);
            _rb.AddTorque(rightAxis * 105f - _rb.angularVelocity * 34f, ForceMode.Force);

            // 3. Wave-slam bow impact detection
            Vector3 bowPos = transform.TransformPoint(new Vector3(0f, -0.15f, 6.4f));
            float bowDepth = ArchipelagoWorld.GetWaterDepth(bowPos.x, bowPos.z);
            OceanMath.SampleWave(bowPos.x, bowPos.z, simTime, preset.WaveScale, preset.WaveSpeedScale, bowDepth, out float bowWaveY, out _);
            float bowVy = _rb.GetPointVelocity(bowPos).y;
            if (bowPos.y < bowWaveY + 0.35f && _prevBowVy < -2.2f && _slamCooldown <= 0f)
            {
                float s = Mathf.Clamp01((-_prevBowVy - 2.0f) / 6.5f);
                LastSlamStrength = Mathf.Max(LastSlamStrength, s);
                _slamCooldown = 0.85f;
                if (_vessel != null) _vessel.TriggerBowSlamSpray(s);
                if (_audio != null && s > 0.16f) _audio.PlayWaveSlam(s);
            }
            _prevBowVy = bowVy;

            // 4. Hydrodynamic propulsion, keel lateral grip, trim & flow-dependent rudder
            Vector3 fwd = transform.forward; fwd.y = 0f; if (fwd.sqrMagnitude > 0.001f) fwd.Normalize();
            Vector3 right = transform.right; right.y = 0f; if (right.sqrMagnitude > 0.001f) right.Normalize();

            Vector3 vel = _rb.linearVelocity;
            ForwardSpeed = Vector3.Dot(vel, fwd);
            float lateralSpeed = Vector3.Dot(vel, right);

            if (submergedCount >= 1)
            {
                float propFactor = Mathf.Clamp01(subSum / 3.5f) * 0.55f + 0.45f * (submergedCount / (float)Probes.Length);
                if (submergedCount < 3) propFactor *= 0.45f; // prop ventilates when bow lifts clear of water
                float thrust = Throttle * 275f * propFactor;
                Vector3 propPos = transform.TransformPoint(new Vector3(0f, -0.42f, -5.4f));
                _rb.AddForceAtPosition(fwd * thrust, propPos, ForceMode.Force);

                // Quadratic forward drag (top ~14 m/s normal / ~18 m/s boost)
                float drag = -ForwardSpeed * (12.0f + Mathf.Abs(ForwardSpeed) * 0.74f);
                _rb.AddForce(fwd * drag, ForceMode.Force);

                // Keel lateral grip prevents sliding sideways like on ice
                _rb.AddForce(right * (-lateralSpeed * 40.0f), ForceMode.Force);

                // Rudder flow-dependent turning torque + authentic heel into turns
                float steerFlow = Mathf.Clamp(Mathf.Abs(ForwardSpeed) / 4.0f, 0.32f, 1.38f);
                float dirSign = ForwardSpeed < -0.5f ? -1f : 1f;
                float turnTorque = Rudder * steerFlow * dirSign * 152f;
                _rb.AddTorque(Vector3.up * turnTorque, ForceMode.Force);
                _rb.AddTorque(transform.forward * (-Rudder * Mathf.Clamp01(Mathf.Abs(ForwardSpeed) / 9f) * 30f), ForceMode.Force);
                // Bow-up trim under acceleration
                _rb.AddTorque(transform.right * (-Throttle * 14f * Mathf.Clamp01(1f - Mathf.Abs(ForwardSpeed) / 9f)), ForceMode.Force);
            }
            else
            {
                // Airborne: mild drag + leveling
                _rb.AddForce(-vel * 0.6f, ForceMode.Force);
            }

            // Mild storm wind push
            _rb.AddForce(new Vector3(-1f, 0f, -0.5f) * (preset.WindStrength * 6.5f), ForceMode.Force);

            // 5. Shoreline grounding probes: soft push-off + seabed drag + hull impact damage
            Vector3 p = transform.position;
            float terrainH = ArchipelagoWorld.GetTerrainHeight(p.x, p.z);
            CurrentDepth = Mathf.Max(0f, -terrainH);
            Grounded = false;
            for (int i = 0; i < GroundProbes.Length; i++)
            {
                Vector3 gp = transform.TransformPoint(GroundProbes[i]);
                float gh = ArchipelagoWorld.GetTerrainHeight(gp.x, gp.z);
                float pen = gh - gp.y;
                if (pen <= 0f) continue;
                Grounded = true;
                // Terrain slope normal (horizontal gradient + slope steepness)
                float e = 1.0f;
                float gx = ArchipelagoWorld.GetTerrainHeight(gp.x + e, gp.z) - ArchipelagoWorld.GetTerrainHeight(gp.x - e, gp.z);
                float gz = ArchipelagoWorld.GetTerrainHeight(gp.x, gp.z + e) - ArchipelagoWorld.GetTerrainHeight(gp.x, gp.z - e);
                Vector3 n = new Vector3(-gx, 2f * e, -gz).normalized;
                float push = Mathf.Min(pen, 2.5f);
                _rb.AddForceAtPosition(n * (push * 190f), gp, ForceMode.Force);
                Vector3 pv = _rb.GetPointVelocity(gp);
                _rb.AddForceAtPosition(-pv * 22f, gp, ForceMode.Force);
                float into = Mathf.Max(0f, -Vector3.Dot(vel, new Vector3(n.x, 0f, n.z).normalized));
                if ((into > 1.6f || pen > 0.55f) && _groundCooldown <= 0f)
                {
                    float dmg = into * 2.2f + pen * 2.5f + Mathf.Max(0f, Mathf.Abs(vel.y) - 2f) * 1.5f;
                    if (dmg > 2.2f) ApplyImpactDamage(dmg, into);
                }
            }

            // Keep within patrol chart bounds
            float bound = ArchipelagoWorld.WorldHalf - 24f;
            if (Mathf.Abs(p.x) > bound || Mathf.Abs(p.z) > bound)
            {
                Vector3 back = new Vector3(-Mathf.Sign(p.x) * (Mathf.Abs(p.x) > bound ? 1f : 0f), 0f, -Mathf.Sign(p.z) * (Mathf.Abs(p.z) > bound ? 1f : 0f));
                _rb.AddForce(back * 260f, ForceMode.Force);
            }

            // Inclinometer readings
            PitchDeg = NoiseMath.WrapAngleDeg(-transform.eulerAngles.x);
            RollDeg = NoiseMath.WrapAngleDeg(-transform.eulerAngles.z);
        }

        private void OnCollisionEnter(Collision col)
        {
            LastCollisionName = col.collider != null ? col.collider.name : "?";
            if (_impactCooldown > 0f) return;
            float rel = col.relativeVelocity.magnitude;
            if (rel > 1.6f)
            {
                ApplyImpactDamage(rel * 2.3f, rel);
            }
        }

        public string LastCollisionName = "";

        public void DebugClearCooldowns()
        {
            _impactCooldown = 0f;
            _groundCooldown = 0f;
            _slamCooldown = 0f;
        }

        /// <summary>Test helper that routes through the real damage pipeline (hull integrity + red flash + impact SFX + toast).</summary>
        public void DebugApplyDamage(float dmg)
        {
            ApplyImpactDamage(dmg, 5f);
        }

        /// <summary>Test helper: teleport the Rigidbody cleanly to any XZ coordinate (syncing physics transforms).</summary>
        public void DebugTeleport(float x, float z, float yawDeg = 0f, float y = 0.6f)
        {
            Vector3 pos = new Vector3(x, y, z);
            Quaternion rot = Quaternion.Euler(0f, yawDeg, 0f);
            _rb.isKinematic = true;
            _rb.interpolation = RigidbodyInterpolation.None;
            _rb.position = pos;
            _rb.rotation = rot;
            transform.SetPositionAndRotation(pos, rot);
            Physics.SyncTransforms();
            _rb.isKinematic = false;
            _rb.useGravity = true;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            _rb.WakeUp();
            _impactCooldown = 0.6f;
            _groundCooldown = 0.6f;
            _slamCooldown = 0.6f;
            LastImpactStrength = 0f;
        }

        private void ApplyImpactDamage(float dmg, float impactSpeed)
        {
            _impactCooldown = 0.65f;
            _groundCooldown = 0.55f;
            float amt = Mathf.Clamp(dmg, 3f, 24f);
            HullIntegrity = Mathf.Max(0f, HullIntegrity - amt);
            float intensity = Mathf.Clamp01(amt / 16f);
            LastImpactStrength = Mathf.Max(LastImpactStrength, intensity);
            if (_audio != null) _audio.PlayCollision(intensity);
        }
    }
}
