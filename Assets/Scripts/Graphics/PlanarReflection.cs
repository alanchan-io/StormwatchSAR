using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Stormwatch.Graphics
{
    /// <summary>
    /// Real-time planar water reflection renderer for Unity 6 URP.
    /// Renders the scene from a mirrored camera into an HDR RenderTexture and feeds
    /// the ocean shader so the lighthouse, cliffs, rescue vessel, and burning freighter
    /// reflect accurately on animated ocean waves.
    /// </summary>
    public class PlanarReflection : MonoBehaviour
    {
        public bool HighQuality = true;
        public float ResolutionScale = 0.65f;

        private Camera _mainCam;
        private Camera _reflCam;
        private RenderTexture _rt;
        private Material _oceanMat;
        private int _lastW, _lastH;

        public void Initialize(Camera mainCam, Material oceanMat)
        {
            _mainCam = mainCam;
            _oceanMat = oceanMat;
            _lastW = Screen.width;
            _lastH = Screen.height;

            // Create mirrored reflection camera
            var go = new GameObject("PlanarReflectionCamera");
            go.transform.SetParent(transform, false);
            _reflCam = go.AddComponent<Camera>();
            _reflCam.enabled = true;
            _reflCam.depth = _mainCam.depth - 10; // render before main camera
            _reflCam.clearFlags = CameraClearFlags.Skybox;
            _reflCam.backgroundColor = Color.black;
            _reflCam.allowHDR = true;
            _reflCam.allowMSAA = false;
            _reflCam.nearClipPlane = 0.3f;
            _reflCam.farClipPlane = 2400f;
            _reflCam.cullingMask = ~(1 << 4); // exclude Water layer (index 4)
            _reflCam.useOcclusionCulling = false;

            var data = _reflCam.GetUniversalAdditionalCameraData();
            if (data != null)
            {
                data.renderPostProcessing = false;
                data.renderShadows = false;
                data.requiresDepthTexture = false;
                data.requiresColorTexture = false;
            }

            EnsureRenderTexture();
            if (_oceanMat != null)
            {
                _oceanMat.SetTexture("_PlanarTex", _rt);
                _oceanMat.SetFloat("_PlanarEnabled", 1f);
            }
        }

        public void RebindOcean(Material oceanMat)
        {
            _oceanMat = oceanMat;
            if (_oceanMat != null && _rt != null)
            {
                _oceanMat.SetTexture("_PlanarTex", _rt);
                _oceanMat.SetFloat("_PlanarEnabled", HighQuality ? 1f : 0f);
            }
        }

        public void SetHighQuality(bool high)
        {
            HighQuality = high;
            if (_reflCam != null) _reflCam.enabled = high;
            if (_oceanMat != null && _rt != null)
            {
                _oceanMat.SetTexture("_PlanarTex", _rt);
                _oceanMat.SetFloat("_PlanarEnabled", high ? 1f : 0f);
            }
        }

        private void EnsureRenderTexture()
        {
            int w = Mathf.Max(256, Mathf.RoundToInt(Screen.width * (HighQuality ? ResolutionScale : 0.4f)));
            int h = Mathf.Max(256, Mathf.RoundToInt(Screen.height * (HighQuality ? ResolutionScale : 0.4f)));
            if (_rt != null && _lastW == Screen.width && _lastH == Screen.height)
            {
                if (_rt.width != w || _rt.height != h) _rt.Release();
                else return;
            }
            if (_rt == null)
            {
                _rt = new RenderTexture(w, h, 16, RenderTextureFormat.DefaultHDR)
                {
                    name = "PlanarReflectionHDR",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    useMipMap = false,
                    autoGenerateMips = false
                };
                _rt.Create();
            }
            else if (_rt.width != w || _rt.height != h)
            {
                _rt.Release();
                _rt.width = w;
                _rt.height = h;
                _rt.Create();
            }
            _lastW = Screen.width;
            _lastH = Screen.height;
            if (_reflCam != null) _reflCam.targetTexture = _rt;
            if (_oceanMat != null) _oceanMat.SetTexture("_PlanarTex", _rt);
        }

        private void LateUpdate()
        {
            if (_mainCam == null || _reflCam == null || _rt == null) return;

            // Main cam depth must be greater than reflection cam depth
            if (_mainCam.depth <= _reflCam.depth) _mainCam.depth = _reflCam.depth + 10;

            EnsureRenderTexture();
            if (!HighQuality || !_reflCam.enabled) return;

            Transform mt = _mainCam.transform;
            Vector3 pos = mt.position;
            Vector3 euler = mt.eulerAngles;

            // Mirror across water plane y = 0 (reflected Y, negated pitch; roll zeroed for stability)
            _reflCam.transform.position = new Vector3(pos.x, -pos.y, pos.z);
            _reflCam.transform.eulerAngles = new Vector3(-euler.x, euler.y, 0f);
            _reflCam.fieldOfView = _mainCam.fieldOfView;
            _reflCam.farClipPlane = _mainCam.farClipPlane;
            _reflCam.aspect = _mainCam.aspect;

            // Oblique near clip plane at water surface to discard underwater terrain geometry
            Vector3 waterPos = new Vector3(0f, 0.03f, 0f);
            Vector3 waterNormal = Vector3.up;
            Vector4 clipPlane = CameraSpacePlane(_reflCam, waterPos, waterNormal, 1.0f);
            _reflCam.projectionMatrix = _reflCam.CalculateObliqueMatrix(clipPlane);
        }

        private static Vector4 CameraSpacePlane(Camera cam, Vector3 pos, Vector3 normal, float sideSign)
        {
            Vector3 offsetPos = pos + normal * 0.05f;
            Matrix4x4 m = cam.worldToCameraMatrix;
            Vector3 cpos = m.MultiplyPoint(offsetPos);
            Vector3 cnormal = m.MultiplyVector(normal).normalized * sideSign;
            return new Vector4(cnormal.x, cnormal.y, cnormal.z, -Vector3.Dot(cpos, cnormal));
        }

        private void OnDestroy()
        {
            if (_rt != null)
            {
                if (_reflCam != null) _reflCam.targetTexture = null;
                _rt.Release();
                Destroy(_rt);
            }
        }
    }
}
