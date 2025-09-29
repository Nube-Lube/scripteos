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

    // Active tracked boxes (with expiration)
    public List<TimedBoundingBox> currentBoundingBoxes = new List<TimedBoundingBox>();
    private ConcurrentQueue<Action> mainThreadActions = new ConcurrentQueue<Action>();

    [SerializeField] private string serverIP = "127.0.0.1";
    [SerializeField] private int serverPort = 65432;

    // How long boxes persist after last update (seconds)
    [SerializeField] private float persistTime = 1f;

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
            // Remove expired boxes
            currentBoundingBoxes.RemoveAll(b => Time.time > b.expireAt);

            // (Optional) Debug logs
            /*
            foreach (var bbox in currentBoundingBoxes)
            {
                Debug.Log(
                    $"[YOLOClient] ID:{bbox.id}, Label:{bbox.label}, Conf:{bbox.confidence:F2}, " +
                    $"Coords:{string.Join(",", bbox.bbox)} (expires {bbox.expireAt:F2})"
                );
            }
            */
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
            Debug.LogError($"[YOLOClient] Connection error: {e.Message}");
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
            string wrappedJson = $"{{\"bboxes\":{json}}}";
            BoundingBox[] boxes = JsonUtility.FromJson<BoundingBoxArray>(wrappedJson).bboxes;

            if (boxes != null && boxes.Length > 0)
            {
                mainThreadActions.Enqueue(() =>
                {
                    lock (this)
                    {
                        foreach (var box in boxes)
                        {
                            // Check if we already have this ID
                            var existing = currentBoundingBoxes.Find(b => b.id == box.id);

                            if (existing != null)
                            {
                                // Refresh
                                existing.confidence = box.confidence;
                                existing.label = box.label;
                                existing.bbox = box.bbox;
                                existing.expireAt = Time.time + persistTime;
                            }
                            else
                            {
                                // Add new
                                currentBoundingBoxes.Add(new TimedBoundingBox(box, Time.time + persistTime));
                            }
                        }
                    }
                });
            }
        }
        catch (Exception e)
        {
            Debug.LogError($"[YOLOClient] JSON parsing error: {e.Message}. Raw input: {json}");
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
        public int id;          // Tracker ID from Python
        public float[] bbox;    // [x1, y1, x2, y2]
        public int label;       // Class label
        public float confidence;
    }

    [Serializable]
    public class BoundingBoxArray
    {
        public BoundingBox[] bboxes;
    }

    // Extended box with expiration time
    public class TimedBoundingBox : BoundingBox
    {
        public float expireAt;

        public TimedBoundingBox(BoundingBox box, float expireTime)
        {
            this.id = box.id;
            this.bbox = box.bbox;
            this.label = box.label;
            this.confidence = box.confidence;
            this.expireAt = expireTime;
        }
    }
}
