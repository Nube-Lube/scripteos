using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;

[CLSCompliant(false)]
public class YOLOClient : MonoBehaviour
{
    private TcpClient client;
    private StreamReader reader;
    private Thread clientThread;
    private bool isRunning;

    public List<BoundingBox> currentBoundingBoxes = new List<BoundingBox>();
    private ConcurrentQueue<Action> mainThreadActions = new ConcurrentQueue<Action>();
    private float buffer;

    [SerializeField] private string serverIP = "127.0.0.1";
    [SerializeField] private int serverPort = 65432;

    void Start()
    {
        isRunning = true;
        clientThread = new Thread(HandleConnection);
        clientThread.IsBackground = true;
        clientThread.Start();
        Debug.Log($"[YOLOClient] Starting client thread. Connecting to {serverIP}:{serverPort}");
    }

    void Update()
    {
        while (mainThreadActions.TryDequeue(out var action))
            action?.Invoke();

        lock (this)
        {
            if (currentBoundingBoxes.Count > 0)
            {
                foreach (var bbox in currentBoundingBoxes)
                {
                    Debug.Log(
                        $"[YOLOClient] BBox - Label: {bbox.label}, Conf: {bbox.confidence:F2}, " +
                        $"Coords: {string.Join(",", bbox.bbox)}"
                    );
                }
            }

            if (Time.time > buffer)
            {
                Debug.Log("[YOLOClient] Buffer expired, clearing boxes.");
                ClearBoxes();
            }
        }
    }

    private void HandleConnection()
    {
        try
        {
            client = new TcpClient(serverIP, serverPort);
            reader = new StreamReader(client.GetStream());
            Debug.Log("[YOLOClient] Connection established.");

            while (isRunning)
            {
                string data = reader.ReadLine();
                if (!string.IsNullOrEmpty(data))
                {
                    Debug.Log($"[YOLOClient] Raw data received: {data}");
                    HandleIncomingData(data);
                }
                else
                {
                    Debug.Log("[YOLOClient] Received empty line from server.");
                }
            }
        }
        catch (Exception e)
        {
            Debug.LogError($"[YOLOClient] Connection error: {e.Message}");
        }
        finally
        {
            reader?.Close();
            client?.Close();
            Debug.Log("[YOLOClient] Connection closed.");
        }
    }

    private void HandleIncomingData(string json)
    {
        try
        {
            // Wrap into expected format
            string wrappedJson = $"{{\"bboxes\":{json}}}";
            Debug.Log($"[YOLOClient] Wrapped JSON for parsing: {wrappedJson}");

            BoundingBox[] boxes = JsonUtility.FromJson<BoundingBoxArray>(wrappedJson).bboxes;

            if (boxes != null && boxes.Length > 0)
            {
                mainThreadActions.Enqueue(() =>
                {
                    buffer = Time.time + 2f;
                    lock (this)
                    {
                        currentBoundingBoxes.Clear();
                        currentBoundingBoxes.AddRange(boxes);
                        Debug.Log($"[YOLOClient] Parsed {boxes.Length} bounding boxes.");
                    }
                });
            }
            else
            {
                Debug.LogWarning("[YOLOClient] No bounding boxes parsed from JSON.");
            }
        }
        catch (Exception e)
        {
            Debug.LogError($"[YOLOClient] JSON parsing error: {e.Message}. Raw input: {json}");
        }
    }

    private void ClearBoxes()
    {
        lock (this)
        {
            currentBoundingBoxes.Clear();
            buffer = Time.time + 2f;
        }
    }

    void OnApplicationQuit()
    {
        isRunning = false;
        clientThread?.Join();
        Debug.Log("[YOLOClient] Application quitting, thread stopped.");
    }

    [Serializable]
    public class BoundingBox
    {
        public float[] bbox;
        public int label;
        public float confidence;
    }

    [Serializable]
    public class BoundingBoxArray
    {
        public BoundingBox[] bboxes;
    }
}
