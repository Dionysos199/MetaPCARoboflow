using PassthroughCameraSamples;
using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using System;
using System.Collections.Generic;
using Meta.XR;
using TMPro;

public class RubiksRoboflowCaller : MonoBehaviour
{
    [Header("Camera & Streaming")]
    [SerializeField] private RawImage imageDisplay;
    [SerializeField] private WebCamTextureManager webCamTextureManager;
    private Texture2D texture2D = null;
    private bool isStreaming = false;

    [Header("3D Scene References")]
    [SerializeField] private EnvironmentRaycastManager envRaycastManager;
    private Camera _mainCamera;
    [SerializeField] private GameObject GUI;
    [SerializeField] private GameObject TextGUI;
    [SerializeField] private GameObject leftHandController;
    [SerializeField] private GameObject CenterEyeAnchor;

    [Header("Rubik's Cube Marker Prefabs")]
    [SerializeField] private RoboflowObject redMarkerPrefab;
    [SerializeField] private RoboflowObject greenMarkerPrefab;
    [SerializeField] private RoboflowObject blueMarkerPrefab;
    [SerializeField] private RoboflowObject yellowMarkerPrefab;
    [SerializeField] private RoboflowObject orangeMarkerPrefab;
    [SerializeField] private RoboflowObject whiteMarkerPrefab;

    private Dictionary<string, RoboflowObject> markerPool = new(); // color → marker instance
    private float minConfidence = 0.4f;

    [Header("Debug Elements")]
    [SerializeField] private TextMeshProUGUI debugText;
    [SerializeField] private TextMeshProUGUI debugHitPointText;
    [SerializeField] private bool DEBUG_MODE = true;

    private RoboflowInferenceClient client;
    private int _callCount = 0;
    private float _callStartTime = 0f;
    private Texture2D result;
    private const int targetWidth = 512;
    private const int targetHeight = 512;
    [SerializeField] private string objectDetectionModel = "rubiks-cube-colors/1";

    [Header("Rubiks tracker")]
    [SerializeField] RubiksTracker rubiksTracker;
    private void Awake()
    {
        _mainCamera = Camera.main;
    }

    private void Start()
    {
        client = new RoboflowInferenceClient(APIKeys.RF_API_KEY, "http://192.168.0.246:9001");

        // Create the marker pool but disable them initially
        CreateMarker("r", redMarkerPrefab);
        CreateMarker("g", greenMarkerPrefab);
        CreateMarker("b", blueMarkerPrefab);
        CreateMarker("y", yellowMarkerPrefab);
        CreateMarker("o", orangeMarkerPrefab);
        CreateMarker("w", whiteMarkerPrefab);

        result = new Texture2D(targetWidth, targetHeight, TextureFormat.RGBA32, false);
        StartCoroutine(initCoroutine());
    }

    private void CreateMarker(string color, RoboflowObject prefab)
    {
        var instance = Instantiate(prefab, Vector3.zero, Quaternion.identity);
        instance.Init();
        instance.Disable();
        markerPool[color] = instance;
    }
    [SerializeField] GameObject DebugTexts;
    private void Update()
    {
        if (OVRInput.GetDown(OVRInput.Button.Start))
        {
            if (!GUI.activeSelf)
            {
                GUI.SetActive(true);
                DebugTexts.SetActive(false);
            }
            else
            {
                GUI.SetActive(false);
            }
        }
    }

    public void onStreamingButtonClicked()
    {
        if (isStreaming)
        {
            isStreaming = false;
            clearPreviousMarkers();
            Debug.Log("Streaming stopped.");
        }
        else
        {
            GUI.SetActive(false);
            isStreaming = true;
            StartCoroutine(callRoboflow());
            Debug.Log("Streaming started.");
        }
    }

    private void initTexture2D()
    {
        texture2D = new Texture2D(webCamTextureManager.WebCamTexture.width, webCamTextureManager.WebCamTexture.height, TextureFormat.RGB24, false);
        texture2D.SetPixels(webCamTextureManager.WebCamTexture.GetPixels());
        texture2D.Apply();
    }

    private void updateTexture2D()
    {
        texture2D.SetPixels(webCamTextureManager.WebCamTexture.GetPixels());
        texture2D.Apply();
    }

    private IEnumerator initCoroutine()
    {
        while (webCamTextureManager.WebCamTexture == null)
            yield return null;

        initialImageDisplay();
        initTexture2D();
    }

    private void initialImageDisplay()
    {
        if (imageDisplay != null && webCamTextureManager.WebCamTexture != null)
        {
            imageDisplay.texture = webCamTextureManager.WebCamTexture;
        }
    }

    private Texture2D resizeTexture(Texture2D source, int targetWidth, int targetHeight)
    {
        var rt = RenderTexture.GetTemporary(targetWidth, targetHeight);
        rt.filterMode = FilterMode.Bilinear;
        var previous = RenderTexture.active;
        RenderTexture.active = rt;
        Graphics.Blit(source, rt);

        result.ReadPixels(new Rect(0, 0, targetWidth, targetHeight), 0, 0);
        result.Apply();

        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(rt);
        return result;
    }

    private IEnumerator callRoboflow()
    {
        _callCount = 0;
        _callStartTime = Time.time;

        while (isStreaming)
        {
            if (texture2D == null)
            {
                yield return null;
                continue;
            }

            updateTexture2D();
            byte[] jpg = resizeTexture(texture2D, 512, 512).EncodeToJPG(80);
            string base64Image = Convert.ToBase64String(jpg);
            var image = new InferenceRequestImage("base64", base64Image);

            bool isDone = false;

            yield return StartCoroutine(client.InferObjectDetection(
                new ObjectDetectionInferenceRequest(objectDetectionModel, image),
                response => { OnResponse(response); isDone = true; },
                error => { Debug.Log(error); debugText.text = error; isDone = true; }
            ));

            yield return new WaitUntil(() => isDone);

            _callCount++;
            float elapsed = Time.time - _callStartTime;
            if (elapsed >= 10f)
            {
                float avgPerSecond = _callCount / elapsed;
                Debug.Log($"Average calls/sec: {avgPerSecond:F2} over {elapsed:F1}s");
                _callCount = 0;
                _callStartTime = Time.time;
            }
        }
    }

    private void OnResponse(ObjectDetectionInferenceResponse response)
    {
        if (response?.Predictions != null && response.Predictions.Count > 0)
        {

            debugText.text = response.ToString();
            renderDetections(response.Predictions);
            rubiksTracker.ProcessPredictions(response.Predictions);
        }
        else
        {
            Debug.Log("No predictions found.");
            clearPreviousMarkers();
        }
    }

    private void clearPreviousMarkers()
    {
        foreach (var marker in markerPool.Values)
        {
            if (marker != null) marker.Disable();
        }
    }

    public void renderDetections(List<ObjectDetectionPrediction> predictions)
    {
        var intrinsics = PassthroughCameraUtils.GetCameraIntrinsics(webCamTextureManager.Eye);
        var camRes = intrinsics.Resolution;
        int imageWidth = 512, imageHeight = 512;
        int i= 0;
        foreach (var pred in predictions)
        {
            i++;
            if (pred.Confidence < minConfidence)
            {
                debugText.text += $"Detection {i} below threshold.\n" +
                    $"Detected {pred.Class} at ({pred.X},{pred.Y}) confidence: {pred.Confidence}\n";
                continue;

            }
            if (!markerPool.TryGetValue(pred.Class.ToLower(), out var marker))
            {
                Debug.Log($"No prefab for class {pred.Class}");
                continue;
            }   
            // Convert center to pixel space
            float perX = pred.X / imageWidth;
            float perY = pred.Y / imageHeight;

            var centerPixel = new Vector2(perX * camRes.x, (1.0f - perY) * camRes.y);
            var centerRay = PassthroughCameraUtils.ScreenPointToRayInWorld(
                webCamTextureManager.Eye,
                new Vector2Int(Mathf.RoundToInt(centerPixel.x), Mathf.RoundToInt(centerPixel.y))
            );
            debugText.text = "hey are we here"+ centerPixel;
       

            if (!envRaycastManager.Raycast(centerRay, out var centerHit))
            {
                debugText.text = "Nothing was hit";
                continue;
            }
            else
                debugText.text += centerHit.point.ToString();
            Vector3 markerWorldPos = centerHit.point;
            
            // Get scale from bounding box corners
            float u1 = (pred.X - pred.Width / 2f) / imageWidth;
            float v1 = (pred.Y - pred.Height / 2f) / imageHeight;
            float u2 = (pred.X + pred.Width / 2f) / imageWidth;
            float v2 = (pred.Y + pred.Height / 2f) / imageHeight;

            var tlPixel = new Vector2Int(Mathf.RoundToInt(u1 * camRes.x), Mathf.RoundToInt((1.0f - v1) * camRes.y));
            var brPixel = new Vector2Int(Mathf.RoundToInt(u2 * camRes.x), Mathf.RoundToInt((1.0f - v2) * camRes.y));

            var tlRay = PassthroughCameraUtils.ScreenPointToRayInWorld(webCamTextureManager.Eye, tlPixel);
            var brRay = PassthroughCameraUtils.ScreenPointToRayInWorld(webCamTextureManager.Eye, brPixel);

            float depth = Vector3.Distance(_mainCamera.transform.position, markerWorldPos);
            Vector3 worldTL = tlRay.GetPoint(depth);
            Vector3 worldBR = brRay.GetPoint(depth);

            Vector3 markerScale = new Vector3(Mathf.Abs(worldBR.x - worldTL.x), Mathf.Abs(worldBR.y - worldTL.y), 1f);

            marker.SuccesfullyTracked(markerWorldPos, CenterEyeAnchor.transform.position);
            marker.SetDebugText($"{pred.Class} {pred.Confidence:F2}");
        }
    }
}
