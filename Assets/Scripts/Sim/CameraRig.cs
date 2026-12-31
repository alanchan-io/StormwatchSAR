using Stormwatch.Core;
using Stormwatch.World;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Stormwatch.Sim
{
    public enum CamMode
    {
        Chase = 0,
        Bridge = 1,
        Cinematic = 2,
        Tactical = 3
    }

    public class CameraRig : MonoBehaviour
    {
        public static readonly string[] ModeLabels = { "追尾", "艦橋", "電影", "俯視" };
        public static readonly string[] ModeButtonLabels = { "追尾視角", "艦橋視角", "電影視角", "俯視視角" };
        public static readonly string[] ModeHints = { "追尾視角（第三人稱跟船）", "艦橋視角（第一人稱掌舵）", "電影環繞視角", "高空俯視戰術視角" };
        public CamMode Mode { get; private set; } = CamMode.Chase;

        private Camera _cam;
        private float _orbitYaw = 0f;
        private float _orbitPitch = 16f;
        private float _chaseDist = 23f;
        private Vector3 _smoothPos;
        private Vector3 _smoothLook;
        private float _cinematicTime;
        private float _shakeMag;
        private bool _snapped;

        private void Awake()
        {
            _cam = GetComponent<Camera>();
            if (_cam == null) _cam = gameObject.AddComponent<Camera>();
            _cam.nearClipPlane = 0.35f;
            _cam.farClipPlane = 2400f;
            _cam.fieldOfView = 56f;
            _cam.allowHDR = true;
            _cam.clearFlags = CameraClearFlags.Skybox;
            var camData = _cam.GetUniversalAdditionalCameraData();
            if (camData != null)
            {
                camData.renderPostProcessing = true;
                camData.renderShadows = true;
                camData.requiresDepthTexture = true;
                camData.requiresColorTexture = true;
                camData.dithering = true;
                camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                camData.antialiasingQuality = AntialiasingQuality.High;
            }
            if (GetComponent<AudioListener>() == null) gameObject.AddComponent<AudioListener>();
        }

        public void CycleMode()
        {
            Mode = (CamMode)(((int)Mode + 1) % 4);
        }

        public void SetMode(CamMode m)
        {
            Mode = m;
        }

        public void SnapNextFrame()
        {
            _snapped = false;
        }

        public void AddShake(float strength)
        {
            _shakeMag = Mathf.Max(_shakeMag, strength);
        }

        public void Tick(float dt, RescueVessel vessel, VesselPhysics physics, bool isTitle)
        {
            _cinematicTime += dt;
            if (physics != null)
            {
                AddShake(physics.LastSlamStrength * 0.42f);
                AddShake(physics.LastImpactStrength * 0.72f);
            }
            _shakeMag = Mathf.Max(0f, _shakeMag - dt * 2.2f);

            // Mouse drag orbit (only outside title UI or right-drag anywhere)
            if (!isTitle)
            {
                Vector2 delta = GameInput.MouseDragDelta(out bool dragging);
                if (dragging)
                {
                    _orbitYaw += delta.x * 0.24f;
                    _orbitPitch = Mathf.Clamp(_orbitPitch - delta.y * 0.18f, 4f, 62f);
                }
                else
                {
                    // Gentle recenter behind stern when sailing forward
                    if (Mode == CamMode.Chase && Mathf.Abs(physics.ForwardSpeed) > 2.5f)
                        _orbitYaw = NoiseMath.Damp(_orbitYaw, 0f, 0.7f, dt);
                }
                float scroll = GameInput.MouseScrollY();
                if (Mathf.Abs(scroll) > 0.01f)
                    _chaseDist = Mathf.Clamp(_chaseDist - scroll * 0.02f, 12f, 46f);
            }

            Vector3 shipPos = vessel.transform.position;
            Vector3 desiredPos;
            Vector3 desiredLook;
            float targetFov = 56f;

            if (isTitle)
            {
                // Hero framing: SAR 104 boat & red-white lighthouse composed in the open right 55% clear of left title card!
                float sway = Mathf.Sin(_cinematicTime * 0.24f) * 6f;
                desiredPos = shipPos + new Vector3(17.5f + sway * 0.35f, 6.0f, 16.5f);
                desiredLook = shipPos + new Vector3(2.6f, 2.4f, -11.0f);
                targetFov = 50f;
            }
            else if (Mode == CamMode.Bridge && vessel.BridgeEye != null)
            {
                // First-person helm view plunging into real rolling swells!
                desiredPos = vessel.BridgeEye.position;
                Quaternion lookRot = vessel.transform.rotation * Quaternion.Euler(0f, _orbitYaw * 0.35f, 0f);
                desiredLook = desiredPos + lookRot * new Vector3(0f, -0.8f, 18f);
                targetFov = 64f;
            }
            else if (Mode == CamMode.Cinematic)
            {
                float a = _cinematicTime * 0.22f + _orbitYaw * 0.02f;
                desiredPos = shipPos + new Vector3(Mathf.Cos(a) * 28f, 8.8f, Mathf.Sin(a) * 28f);
                desiredLook = shipPos + Vector3.up * 2.4f;
                targetFov = 48f;
            }
            else if (Mode == CamMode.Tactical)
            {
                desiredPos = shipPos + new Vector3(0f, 86f, -26f);
                desiredLook = shipPos + vessel.transform.forward * 10f;
                targetFov = 54f;
            }
            else // Chase
            {
                float yaw = vessel.transform.eulerAngles.y + _orbitYaw;
                Quaternion rot = Quaternion.Euler(_orbitPitch, yaw, 0f);
                Vector3 offset = rot * new Vector3(0f, 0f, -_chaseDist);
                desiredPos = shipPos + new Vector3(0f, 3.8f, 0f) + offset;
                desiredLook = shipPos + Vector3.up * 2.2f + vessel.transform.forward * 4.5f;
                targetFov = 56f + Mathf.Clamp01(Mathf.Abs(physics.ForwardSpeed) / 16f) * 8f;
            }

            // Prevent camera from dipping below wave crests
            if (Mode != CamMode.Bridge)
            {
                float minWaveY = 1.6f;
                OceanMath.SampleWave(desiredPos.x, desiredPos.z, _cinematicTime, 1.0f, 0.92f, 20f, out float wy, out _);
                if (desiredPos.y < wy + minWaveY) desiredPos.y = wy + minWaveY;
            }

            if (!_snapped || Mode == CamMode.Bridge)
            {
                _smoothPos = desiredPos;
                _smoothLook = desiredLook;
                _snapped = true;
            }
            else
            {
                float spd = isTitle ? 2.4f : 5.5f;
                _smoothPos = Vector3.Lerp(_smoothPos, desiredPos, 1f - Mathf.Exp(-spd * dt));
                _smoothLook = Vector3.Lerp(_smoothLook, desiredLook, 1f - Mathf.Exp(-7.5f * dt));
            }

            Vector3 shake = Vector3.zero;
            if (_shakeMag > 0.01f)
            {
                shake = Random.insideUnitSphere * (_shakeMag * 0.55f);
            }

            transform.position = _smoothPos + shake;
            transform.LookAt(_smoothLook);
            if (Mode == CamMode.Bridge && vessel != null)
            {
                // First-person helm view: follow the vessel's roll & pitch so the horizon tilts naturally.
                // IMPORTANT: eulerAngles.z wraps 0..360 (e.g. -3° becomes 357°). Use DeltaAngle so the camera
                // never flips upside-down when the hull rolls slightly the other way.
                float roll = Mathf.Clamp(Mathf.DeltaAngle(0f, vessel.transform.eulerAngles.z), -38f, 38f);
                float pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, vessel.transform.eulerAngles.x), -22f, 22f);
                Vector3 e = transform.eulerAngles;
                transform.rotation = Quaternion.Euler(e.x + pitch * 0.55f, e.y, roll * 0.78f);
            }
            _cam.fieldOfView = NoiseMath.Damp(_cam.fieldOfView, targetFov, 4f, dt);
        }
    }
}
