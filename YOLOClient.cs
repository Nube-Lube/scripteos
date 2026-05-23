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
    // CHANGE: smoothing variables
    [Header("Smoother")]
    [SerializeField] private float posSmoothFactor = 0.2f;
    [SerializeField] private float snapDistPx = 120f;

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

    // CHANGE: smooth tracked boxes to simplify calculations later on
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
                                existing.bbox = GetSmoothedBoundingBox(existing, box);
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

    // CHANGE: smooth bbox around center except for large jumps, which is out of our jurisdiction
    private float[] GetSmoothedBoundingBox(TimedBoundingBox existing, BoundingBox incoming)
    {
        float[] dirtyBox = CloneBoundingBox(incoming.bbox);
        if (!ShouldSmoothLabel(incoming.label))
        {
            existing.smoothedAnchor = GetBoxCenter(dirtyBox);
            existing.hasSmoothedAnchor = true;
            return dirtyBox;
        }

        Vector2 dirtyAnchor = GetBoxCenter(dirtyBox);
        if (!existing.hasSmoothedAnchor)
        {
            existing.smoothedAnchor = dirtyAnchor;
            existing.hasSmoothedAnchor = true;
            return dirtyBox;
        }
        if (Vector2.Distance(existing.smoothedAnchor, dirtyAnchor) >= snapDistPx)
        {
            existing.smoothedAnchor = dirtyAnchor;
        }
        else
        {
            existing.smoothedAnchor = Vector2.Lerp(existing.smoothedAnchor, dirtyAnchor, posSmoothFactor);
        }

        return RecenterBoundingBox(dirtyBox, existing.smoothedAnchor);
    }

    // CHANGE: skip smoothing for unstable things like bullets (smooth bullets later)
    private bool ShouldSmoothLabel(int label)
    {
        return label != 1;
    }

    // CHANGE: use bbox centers as they are less susceptible to height/width weirdness
    private static Vector2 GetBoxCenter(float[] bbox)
    {
        return new Vector2(
            (bbox[0] + bbox[2]) / 2.0f,
            (bbox[1] + bbox[3]) / 2.0f
        );
    }

    // CHANGE: rebuild bbox around the smoothed center
    private static float[] RecenterBoundingBox(float[] bbox, Vector2 anchor)
    {
        float width = bbox[2] - bbox[0];
        float height = bbox[3] - bbox[1];
        float halfWidth = width / 2.0f;
        float halfHeight = height / 2.0f;

        return new float[]
        {
            anchor.x - halfWidth,
            anchor.y - halfHeight,
            anchor.x + halfWidth,
            anchor.y + halfHeight
        };
    }

    // CHANGE: clone bboxes to seperate them from the original dirty format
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

    // CHANGE: store smoothing state with each detection to preserve the averaging velocity across frames
    public class TimedBoundingBox : BoundingBox
    {
        public float expireAt;
        // CHANGE: check for smoothed anchors
        public Vector2 smoothedAnchor;
        public bool hasSmoothedAnchor;

        public TimedBoundingBox(BoundingBox box, float expireTime)
        {
            id = box.id;
            bbox = CloneBoundingBox(box.bbox);
            label = box.label;
            confidence = box.confidence;
            expireAt = expireTime;
            smoothedAnchor = GetBoxCenter(bbox);
            hasSmoothedAnchor = true;
        }
    }
}
