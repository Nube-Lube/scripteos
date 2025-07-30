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
    }

    void Update()
    {
        while (mainThreadActions.TryDequeue(out var action))
            action?.Invoke();

        lock (this)
        {
                /*            foreach (var bbox in currentBoundingBoxes)
                                Debug.Log($"BBox: {bbox.bbox[0]}, {bbox.bbox[1]}, {bbox.bbox[2]}, {bbox.bbox[3]}");*/

                if (Time.time > buffer)
                ClearBoxes();
        }
    }

    private void HandleConnection()
    {
        try
        {
            client = new TcpClient(serverIP, serverPort);
            reader = new StreamReader(client.GetStream());

            while (isRunning)
            {
                string data = reader.ReadLine();
                if (!string.IsNullOrEmpty(data))
                    HandleIncomingData(data);
            }
        }
        catch (Exception e)
        {
            Debug.LogError($"[Thread] Error: {e.Message}");
        }
        finally
        {
            reader?.Close();
            client?.Close();
        }
    }

    private void HandleIncomingData(string json)
    {
        try
        {
            BoundingBox[] boxes = JsonUtility.FromJson<BoundingBoxArray>($"{{\"bboxes\":{json}}}").bboxes;

            mainThreadActions.Enqueue(() =>
            {
                buffer = Time.time + 2f;
                lock (this)
                {
                    currentBoundingBoxes.Clear();
                    currentBoundingBoxes.AddRange(boxes);
                }
            });
        }
        catch (Exception e)
        {
            Debug.LogError($"[Thread] JSON Error: {e.Message}");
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
