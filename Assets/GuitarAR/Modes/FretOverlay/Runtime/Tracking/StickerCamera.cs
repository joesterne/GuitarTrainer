using System;
using System.Collections.Generic;
using Meta.XR;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Android;
using UnityEngine.Rendering;

namespace GuitarAR.Modes.FretOverlay
{
    public enum StickerCameraState { Off, Asking, Refused, Starting, Running, Unavailable }

    /// <summary>Supplies sticker sightings: the headset camera, or a simulation in tests.</summary>
    public interface IStickerSource
    {
        StickerCameraState State { get; }

        /// <summary>
        /// Raised for every image searched, including those without stickers: the time the picture was
        /// taken in seconds, where the camera was then, and what it saw.
        /// </summary>
        event Action<double, CameraView, NativeArray<StickerSighting>> Searched;

        /// <summary>The present moment, on the same clock as the times of the pictures.</summary>
        double Now { get; }

        /// <summary>
        /// Asked before each picture is searched, to fill in the areas worth searching. Leaving the list
        /// empty searches everything, which takes many times longer.
        /// </summary>
        Action<double, CameraView, List<RectInt>> WhereToLook { get; set; }

        void Begin();
        void End();
    }

    /// <summary>
    /// Looks for stickers through one of the headset's cameras. Pictures are searched on the headset
    /// and then overwritten. They are never saved or sent anywhere.
    /// </summary>
    public sealed class StickerCamera : MonoBehaviour, IStickerSource
    {
        const float StartTimeout = 10f;

        PassthroughCameraAccess _camera;
        StickerDetector _detector;
        CameraView _view;
        double _time;
        readonly List<RectInt> _areas = new List<RectInt>();
        bool _reading, _flipRows;
        float _startedAt;

        public StickerCameraState State { get; private set; }

        public event Action<double, CameraView, NativeArray<StickerSighting>> Searched;

        public Action<double, CameraView, List<RectInt>> WhereToLook { get; set; }

        // The camera stamps its pictures with the headset's ordinary clock.
        public double Now => Seconds(DateTime.UtcNow);

        static double Seconds(DateTime time) => (time - DateTime.UnixEpoch).TotalSeconds;

        public void Begin()
        {
            if (State is StickerCameraState.Asking or StickerCameraState.Starting or StickerCameraState.Running) return;
            if (!PassthroughCameraAccess.IsSupported)
            {
                State = StickerCameraState.Unavailable;
                return;
            }
            string permission = OVRPermissionsRequester.PassthroughCameraAccessPermission;
            if (Permission.HasUserAuthorizedPermission(permission))
            {
                StartCamera();
                return;
            }
            State = StickerCameraState.Asking;
            var answer = new PermissionCallbacks();
            answer.PermissionGranted += _ => { if (this != null && State == StickerCameraState.Asking) StartCamera(); };
            answer.PermissionDenied += _ => { if (this != null && State == StickerCameraState.Asking) State = StickerCameraState.Refused; };
            Permission.RequestUserPermission(permission, answer);
        }

        void StartCamera()
        {
            // The camera starts as soon as it is enabled, so set it up on an inactive object.
            var go = new GameObject("Headset Camera");
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            _camera = go.AddComponent<PassthroughCameraAccess>();
            _camera.CameraPosition = PassthroughCameraAccess.CameraPositionType.Left;
            _camera.RequestedResolution = new Vector2Int(1280, 960);
            go.SetActive(true);
            _startedAt = Time.unscaledTime;
            State = StickerCameraState.Starting;
        }

        public void End()
        {
            State = StickerCameraState.Off;
            if (_camera != null) Destroy(_camera.gameObject);
            _camera = null;
            // A picture may still be on its way into the detector's memory.
            if (_reading) AsyncGPUReadback.WaitAllRequests();
            _reading = false;
            _detector?.Dispose();
            _detector = null;
        }

        void OnDestroy() => End();

        void Update()
        {
            if (_camera == null) return;
            if (!_camera.IsPlaying)
            {
                if (State == StickerCameraState.Starting && Time.unscaledTime - _startedAt > StartTimeout)
                {
                    End();
                    State = StickerCameraState.Unavailable;
                }
                return;
            }
            State = StickerCameraState.Running;

            if (_detector != null && _detector.TryFinish(out NativeList<StickerSighting> found))
            {
                // Which way up the rows arrive is up to the graphics driver, so correct it if it's wrong.
                if (found.Length == 0 && _detector.SawMirrored) _flipRows = !_flipRows;
                Searched?.Invoke(_time, _view, found.AsArray());
            }
            if (_reading || !_camera.IsUpdatedThisFrame || _detector != null && _detector.Busy) return;

            Vector2Int size = _camera.CurrentResolution;
            _detector ??= new StickerDetector(size.x, size.y);
            // The camera pose belongs to the moment the picture was taken, so turning the head adds no lag.
            _view = ViewOf(_camera, size);
            _time = Seconds(_camera.Timestamp);
            _reading = true;
            PassthroughCameraAccess camera = _camera;
            NativeArray<Color32> pixels = _detector.Pixels;
            AsyncGPUReadback.RequestIntoNativeArray(ref pixels, _camera.GetTexture(), 0, request =>
            {
                if (this == null || camera != _camera || !_reading) return;
                _reading = false;
                if (request.hasError) return;
                _areas.Clear();
                WhereToLook?.Invoke(_time, _view, _areas);
                _detector.Begin(_flipRows, _areas);
            });
        }

        static CameraView ViewOf(PassthroughCameraAccess camera, Vector2Int size)
        {
            Vector3 low = camera.ViewportPointToRay(Vector2.zero, Pose.identity).direction;
            Vector3 high = camera.ViewportPointToRay(Vector2.one, Pose.identity).direction;
            double2 from = new double2(low.x, low.y) / low.z, to = new double2(high.x, high.y) / high.z;
            double2 focal = new double2(size.x, size.y) / (to - from);
            return new CameraView { Pose = new Rigid(camera.GetCameraPose()), Focal = focal, Centre = -from * focal };
        }
    }
}
