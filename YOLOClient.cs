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

    public List<TimedBoundingBox> currentBoundingBoxes = new List<TimedBoundingBox>();
    private ConcurrentQueue<Action> mainThreadActions = new ConcurrentQueue<Action>();

    [SerializeField] private string serverIP = "127.0.0.1";
    [SerializeField] private int serverPort = 65432;
    [SerializeField] private float persistTime = 1f;

    // CHANGE2: Remove vars

    [Header("Window Info")]
    public Vector2 windowSize; // current capture window size
    [SerializeField] private GameManager gameManager; // link to update detectSize scaling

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
            currentBoundingBoxes.RemoveAll(b => Time.time > b.expireAt);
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
        catch (Exception)
        {
        }
        finally
        {
            reader?.Close();
            client?.Close();
        }
    }

    // CHANGE: keep raw data
    private void HandleIncomingData(string json)
    {
        try
        {
            DetectionPacket packet = JsonUtility.FromJson<DetectionPacket>(json);
            if (packet == null) return;

            mainThreadActions.Enqueue(() =>
            {
                if (packet.window != null && packet.window.Length == 2)
                {
                    windowSize = new Vector2(packet.window[0], packet.window[1]);
                    if (gameManager != null)
                        gameManager.UpdateWindowSize(windowSize);
                }

                if (packet.bboxes != null && packet.bboxes.Length > 0)
                {
                    lock (this)
                    {
                        foreach (var box in packet.bboxes)
                        {
                            float duration = box.linger > 0 ? box.linger : persistTime;
                            var existing = currentBoundingBoxes.Find(b => b.id == box.id);
                            if (existing != null)
                            {
                                existing.confidence = box.confidence;
                                existing.label = box.label;
                                existing.bbox = CloneBoundingBox(box.bbox);
                                existing.expireAt = Time.time + duration;
                            }
                            else
                            {
                                currentBoundingBoxes.Add(new TimedBoundingBox(box, Time.time + duration));
                            }
                        }
                    }
                }
            });
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Parse error: {e.Message}");
        }
    }

    // CHANGE: clone bboxes to seperate them from data
    private static float[] CloneBoundingBox(float[] bbox)
    {
        return new float[] { bbox[0], bbox[1], bbox[2], bbox[3] };
    }

    void OnApplicationQuit()
    {
        isRunning = false;
        clientThread?.Join();
    }

    [Serializable]
    public class DetectionPacket
    {
        public float[] window;       // [width, height]
        public BoundingBox[] bboxes; // detection list
    }

    [Serializable]
    public class BoundingBox
    {
        public int id;
        public float[] bbox;
        public int label;
        public float confidence;
        public float linger = 1f; // default if Python didn't send
    }

    // CHANGE: keep detections light and only track velocites
    public class TimedBoundingBox : BoundingBox
    {
        public float expireAt;

        public TimedBoundingBox(BoundingBox box, float expireTime)
        {
            id = box.id;
            bbox = CloneBoundingBox(box.bbox);
            label = box.label;
            confidence = box.confidence;
            expireAt = expireTime;
        }
    }
}
