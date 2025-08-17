using PassthroughCameraSamples;
using System.Collections.Generic;
using System;
using UnityEngine;
using System.Collections;

public class RoboflowStreamer : MonoBehaviour
{
    [SerializeField] private WebCamTextureManager webCamTextureManager;
    [SerializeField] private string modelId;
    [SerializeField] private int targetWidth = 512;
    [SerializeField] private int targetHeight = 512;
    [SerializeField] private float minConfidence = 0.84f;

    private RoboflowInferenceClient client;
    private Texture2D frameBuffer;
    private Texture2D resizedBuffer;
    private bool isStreaming = false;

    public event Action<List<ObjectDetectionPrediction>> OnPredictions;

    private void Start()
    {
        client = new RoboflowInferenceClient(APIKeys.RF_API_KEY, "http://192.168.178.99:9001");
        resizedBuffer = new Texture2D(targetWidth, targetHeight, TextureFormat.RGBA32, false);
        StartCoroutine(InitWebcamCoroutine());
    }

    private IEnumerator InitWebcamCoroutine()
    {
        while (webCamTextureManager.WebCamTexture == null)
            yield return null;

        frameBuffer = new Texture2D(webCamTextureManager.WebCamTexture.width,
                                    webCamTextureManager.WebCamTexture.height,
                                    TextureFormat.RGB24, false);
    }

    public void StartStreaming()
    {
        if (!isStreaming)
        {
            isStreaming = true;
            StartCoroutine(StreamLoop());
        }
    }

    public void StopStreaming()
    {
        isStreaming = false;
    }

    private IEnumerator StreamLoop()
    {
        while (isStreaming)
        {
            UpdateFrameBuffer();
            byte[] jpg = ResizeTexture(frameBuffer, targetWidth, targetHeight).EncodeToJPG(80);
            string base64Image = Convert.ToBase64String(jpg);
            var image = new InferenceRequestImage("base64", base64Image);

            bool done = false;
            yield return StartCoroutine(client.InferObjectDetection(
                new ObjectDetectionInferenceRequest(modelId, image),
                response => { HandleResponse(response); done = true; },
                error => { Debug.LogError(error); done = true; }
            ));
            yield return new WaitUntil(() => done);
        }
    }

    private void UpdateFrameBuffer()
    {
        frameBuffer.SetPixels(webCamTextureManager.WebCamTexture.GetPixels());
        frameBuffer.Apply();
    }

    private Texture2D ResizeTexture(Texture2D source, int width, int height)
    {
        var rt = RenderTexture.GetTemporary(width, height);
        Graphics.Blit(source, rt);
        RenderTexture.active = rt;
        resizedBuffer.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        resizedBuffer.Apply();
        RenderTexture.active = null;
        RenderTexture.ReleaseTemporary(rt);
        return resizedBuffer;
    }

    private void HandleResponse(ObjectDetectionInferenceResponse response)
    {
        if (response?.Predictions != null)
        {
            OnPredictions?.Invoke(response.Predictions);
        }
    }
}
