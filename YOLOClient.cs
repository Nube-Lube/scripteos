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
    // CHANGE: smoothing options.
    // TODO: Verify that this header is correct and options are visible
    [Header("Smoother")]
    /// bounding box smoothing factor
    [SerializeField] private float smoothingMulter = 0.2f;
    /// snapping distance in pixels
    [SerializeField] private float snapDist = 120f;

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

    // CHANGE: smooth tracked corner points and replace bbox for future code to use better coordinates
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
                            // CHANGE: linger here
                            float duration = box.linger > 0 ? box.linger : persistTime;
                            var existing = currentBoundingBoxes.Find(b => b.id == box.id);
                            if (existing != null)
                            {
                                existing.confidence = box.confidence;
                                existing.label = box.label;
                                // CHANGE: replace with smoothed bounding box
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

    // CHANGE: smooth bbox function if the change is less than the snapping distance set above.
    // If they move too much it is just accepted as teleportation
    private float[] GetSmoothedBoundingBox(TimedBoundingBox existing, BoundingBox incoming)
    {
        float[] dirtyBox = CloneBoundingBox(incoming.bbox);
        // if does not have a label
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
        // good place for optimization later? (distSq) This is safer for now
        if (Vector2.Distance(existing.smoothedAnchor, dirtyAnchor) >= snapDist)
        {
            existing.smoothedAnchor = dirtyAnchor;
        }
        else
        {
            existing.smoothedAnchor = Vector2.Lerp(existing.smoothedAnchor, dirtyAnchor, smoothingMulter);
        }

        return RecenterBoundingBox(dirtyBox, existing.smoothedAnchor);
    }

    // CHANGE: skip stuff without stable ids like bullets
    private bool ShouldSmoothLabel(int label)
    {
        return label != 1;
    }

    // CHANGE: no need for comments if you just use damn function calls
    private static Vector2 GetBoxCenter(float[] bbox)
    {
        return new Vector2(
            (bbox[0] + bbox[2]) / 2.0f,
            (bbox[1] + bbox[3]) / 2.0f
        );
    }

    // CHANGE: set the bounding box to the smoothed box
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

    // CHANGE: functional way to clone the box without needing comments vbgrnuij nujig ew ewnoig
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

    // CHANGE: Store smoothing state alongside each detection so averaging persists across frames for the same tracked id.
    public class TimedBoundingBox : BoundingBox
    {
        public float expireAt;
        // CHANGE: add smoothed functions to the bounding box
        public Vector2 smoothedAnchor;
        public bool hasSmoothedAnchor;

        public TimedBoundingBox(BoundingBox box, float expireTime)
        {
            id = box.id;
            bbox = CloneBoundingBox(box.bbox);
            label = box.label;
            confidence = box.confidence;
            expireAt = expireTime;
            // CHANGE: smooth box here
            smoothedAnchor = GetBoxCenter(bbox);
            hasSmoothedAnchor = true;
        }
    }
}
