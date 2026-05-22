import socket
import json
import os
import cv2
import numpy as np
import time
import dxcam
import win32gui
from ultralytics import YOLO
from boxmot.tracker_zoo import create_tracker

# =========================
#   CONFIGURATION
# =========================
WINDOW_TITLE = "BlueStacks App Player"
#MODEL_PATH = r"C:\Users\secre\visionarse\alpha0.pt"
MODEL2_PATH = r"C:\Users\secre\visionarse\alpha0.pt" #"C:\Users\secre\visionarse\runs\detect\train62\weights\last.pt" 
TRACKER_CFG = r"C:\\Users\\secre\\visionarse\\venv\\Lib\\site-packages\\boxmot\\configs\\bytetrack.yaml"
SAVE_DIR = "capture_frames"
os.makedirs(SAVE_DIR, exist_ok=True)

HOST, PORT = "127.0.0.1", 65432

# class-specific confidence thresholds
class_conf = {
    1: 0.5,  # bullets
    0: 0.6,  # player
    2: 0.6,  # enemies
    3: 0.5
}

# class-specific linger times (seconds)
class_linger = {
    0: 1.0,  # player
    1: 0.1, # bullets disappear faster
    2: 1.0,  # enemies
    3: 1.0
}

# =========================
#   WINDOW REGION DETECTION
# =========================
def get_window_rect(title):
    hwnd = win32gui.FindWindow(None, title)
    if not hwnd:
        raise Exception(f"Window '{title}' not found.")
    return win32gui.GetWindowRect(hwnd)

# =========================
#   INITIALIZATION
# =========================
print("Loading YOLO models...")
model2 = YOLO(MODEL2_PATH).to("cuda")
model2.overrides["verbose"] = False

print("Creating tracker...")
tracker = create_tracker("bytetrack", TRACKER_CFG, device="cuda")

# Setup TCP
print(f"Starting TCP server at {HOST}:{PORT}")
server_socket = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
server_socket.bind((HOST, PORT))
server_socket.listen(1)
conn, addr = server_socket.accept()
print(f"Connected by {addr}")

# Setup DXCam
region = get_window_rect(WINDOW_TITLE)
print(f"Capturing region: {region}")
camera = dxcam.create(output_idx=0)
camera.start(region=region, target_fps=50)

# =========================
#   MAIN LOOP
# =========================
frame_count = 0
print("Starting main loop...")

try:
    while True:
        loop_start = time.time()

        # --- Capture frame ---
        t0 = time.time()
        clean_frame = camera.get_latest_frame()
        if clean_frame is None:
            time.sleep(0.005)
            continue
        capture_time = time.time() - t0

        # --- Convert to BGR for OpenCV ---
        frame = cv2.cvtColor(clean_frame.copy(), cv2.COLOR_RGBA2BGR)

        # --- Inference ---
        t1 = time.time()
        results2 = model2(frame, verbose=False, conf=0.1)[0]
        inference_time = time.time() - t1

        # --- Parse detections ---
        detections = []
        bullet_detections = []
        class_counts = {}

        for box in results2.boxes:
            x1, y1, x2, y2 = box.xyxy[0].tolist()
            conf = float(box.conf[0])
            cls = int(box.cls[0])
            if conf < class_conf.get(cls, 0.3):
                continue

            class_counts[cls] = class_counts.get(cls, 0) + 1

            if cls == 1:
                bullet_detections.append([x1, y1, x2, y2, conf, cls])
            else:
                detections.append([x1, y1, x2, y2, conf, cls])

        print(f"[Frame {frame_count:05d}] Detected classes: {class_counts}")

        # --- Tracker (non-bullets only) ---
        t2 = time.time()
        dets_array = np.array(detections) if detections else np.empty((0, 6))
        tracks = tracker.update(dets_array, frame)
        track_time = time.time() - t2

        # --- Draw boxes ---
        font = cv2.FONT_HERSHEY_SIMPLEX
        for track in tracks:
            x1, y1, x2, y2 = map(int, track[:4])
            label = int(track[6])
            conf = float(track[5])
            color = (0, 255, 0) if label == 0 else (0, 0, 255) if label == 2 else (255, 255, 255)
            cv2.rectangle(frame, (x1, y1), (x2, y2), color, 2)
            cv2.putText(frame, f"{conf*100:.1f}%", (x1, y1-5), font, 0.5, color, 1)

        for bullet in bullet_detections:
            x1, y1, x2, y2 = map(int, bullet[:4])
            conf = bullet[4]
            cv2.rectangle(frame, (x1, y1), (x2, y2), (0,165,255), 2)
            cv2.putText(frame, f"{conf*100:.1f}%", (x1, y1-5), font, 0.5, (0,165,255), 1)

        # --- Pack frame data for Unity ---
        frame_data = []

        for track in tracks:
            cls = int(track[6])
            frame_data.append({
                "id": int(track[4]),
                "bbox": [float(track[0]), float(track[1]), float(track[2]), float(track[3])],
                "label": cls,
                "confidence": float(track[5]),
                "linger": class_linger.get(cls, 1.0)
            })

        for i, bullet in enumerate(bullet_detections):
            cls = int(bullet[5])
            bullet_id = frame_count * 1000 + i
            frame_data.append({
                "id": bullet_id,
                "bbox": [float(bullet[0]), float(bullet[1]), float(bullet[2]), float(bullet[3])],
                "label": cls,
                "confidence": float(bullet[4]),
                "linger": class_linger.get(cls, 0.1)
            })

        # --- Send to Unity ---
        t3 = time.time()
        if frame_data:
            window_w = region[2] - region[0]
            window_h = region[3] - region[1]
            packet = {"window": [window_w, window_h], "bboxes": frame_data}
            conn.sendall(json.dumps(packet).encode() + b"\n")
        send_time = time.time() - t3

        # --- Save frame periodically ---
        if frame_count % 30 == 40:
            cv2.imwrite(os.path.join(SAVE_DIR, f"frame_{frame_count:05d}.png"), frame)

        # --- Timing ---
        total_time = time.time() - loop_start
        #print(
        #    f"[Frame {frame_count:05d}] Capture: {capture_time*1000:.1f} ms | "
        #    f"Infer: {inference_time*1000:.1f} ms | Track: {track_time*1000:.1f} ms | "
        #    f"Send: {send_time*1000:.1f} ms | Total: {total_time*1000:.1f} ms"
        #)

        frame_count += 1
        time.sleep(0.001)

except BrokenPipeError:
    print("Unity disconnected.")
finally:
    camera.stop()
    conn.close()
    server_socket.close()
    print("Server shut down.")
