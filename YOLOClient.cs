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

    public List<TimedBoundingBox> currentBoundingBoxes =
        new List<TimedBoundingBox>();

    // Health fill proportion (0–1) received from the server for the player (class 0)
    public float playerHealth = 1f;

    private ConcurrentQueue<Action> mainThreadActions =
        new ConcurrentQueue<Action>();

    [SerializeField]
    private string serverIP = "127.0.0.1";

    [SerializeField]
    private int serverPort = 65432;

    [SerializeField]
    private float persistTime = 0.1f;

    [Header("Window Info")]
    public Vector2 windowSize;

    [SerializeField]
    private GameManager gameManager;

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
            currentBoundingBoxes.RemoveAll(
                b => Time.time > b.expireAt
            );
        }
    }

    private void HandleConnection()
    {
        try
        {
            client = new TcpClient(serverIP, serverPort);

            reader = new StreamReader(
                client.GetStream()
            );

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

    private void HandleIncomingData(string json)
    {
        try
        {
            DetectionPacket packet =
                JsonUtility.FromJson<DetectionPacket>(json);

            if (packet == null)
                return;

            mainThreadActions.Enqueue(() =>
            {
                // window size
                if (
                    packet.window != null
                    && packet.window.Length == 2
                )
                {
                    windowSize = new Vector2(
                        packet.window[0],
                        packet.window[1]
                    );
    
                    if (gameManager != null)
                        gameManager.UpdateWindowSize(windowSize);
                }
    
                // top-level health (independent of bboxes)
                if (gameManager != null)
                {
                    playerHealth = packet.health;
                    gameManager.UpdateMainHealth(playerHealth);
                    gameManager.UpdateUIState(
                        packet.superAvailable,
                        packet.menuFill1,
                        packet.menuFill2
                    );
                    /* UnityEngine.Debug.Log(
                        $"[YOLOClient] superAvailable={packet.superAvailable:F3} " +
                        $"menuFill1={packet.menuFill1:F3} " +
                        $"menuFill2={packet.menuFill2:F3}"
                    ); */
                }
    
                // detections
                if (
                    packet.bboxes != null
                    && packet.bboxes.Length > 0
                )
                {
                    lock (this)
                    {
                        foreach (var box in packet.bboxes)
                        {
                            float duration =
                                box.linger > 0
                                ? box.linger
                                : persistTime;
    
                            var existing =
                                currentBoundingBoxes.Find(
                                    b => b.id == box.id
                                );
    
                            if (existing != null)
                            {
                                existing.confidence = box.confidence;
                                existing.label = box.label;
    
                                existing.bbox =
                                    CloneBoundingBox(box.bbox);
    
                                existing.expireAt =
                                    Time.time + duration;
                            }
                            else
                            {
                                currentBoundingBoxes.Add(
                                    new TimedBoundingBox(
                                        box,
                                        Time.time + duration
                                    )
                                );
                            }
                        }
                    }
                }
            });
        }
        catch (Exception e)
        {
            Debug.LogWarning(
                $"Parse error: {e.Message}"
            );
        }
    }

    private static float[] CloneBoundingBox(float[] bbox)
    {
        return new float[]
        {
            bbox[0],
            bbox[1],
            bbox[2],
            bbox[3]
        };
    }

    void OnApplicationQuit()
    {
        isRunning = false;

        clientThread?.Join();
    }

    [Serializable]
    public class DetectionPacket
    {
        public float[] window;
        public BoundingBox[] bboxes;
        public float health; // top-level player health fill (0–1), independent of bboxes
        public float superAvailable; // super button fill (0–1)
        public float menuFill1; // menu target-1 fill (0–1)
        public float menuFill2; // menu target-2 fill (0–1)
    }

    [Serializable]
    public class BoundingBox
    {
        public int id;
    
        public float[] bbox;
    
        public int label;
    
        public float confidence;
    
        public float linger = 1f;
    }
    
    public class TimedBoundingBox : BoundingBox
    {
        public float expireAt;
    
        public TimedBoundingBox(
            BoundingBox box,
            float expireTime
        )
        {
            id = box.id;
    
            bbox = CloneBoundingBox(box.bbox);
    
            label = box.label;
    
            confidence = box.confidence;
    
            linger = box.linger;
    
            expireAt = expireTime;
        }
    }
}