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
# CONFIGURATION
# =========================
WINDOW_TITLE = "BlueStacks App Player"
MODEL2_PATH = r"C:\Users\secre\visionarse\alpha0.pt"
TRACKER_CFG = r"C:\\Users\\secre\\visionarse\\venv\\Lib\\site-packages\\boxmot\\configs\\bytetrack.yaml"
SAVE_DIR = "capture_frames"
os.makedirs(SAVE_DIR, exist_ok=True)

HOST, PORT = "127.0.0.1", 65432

# =========================
# CLASS SETTINGS
# =========================
class_conf = {
    1: 0.5,  # bullets
    0: 0.6,  # player
    2: 0.1,  # enemies
    3: 0.5
}

class_linger = {
    0: 1.0,
    1: 0.1,
    2: 1.0,
    3: 1.0
}

# =========================
# HEALTH BAR SETTINGS
# =========================
HEALTH_BAR_WIDTH = 80
HEALTH_BAR_HEIGHT = 15
HEALTH_BAR_Y_OFFSET = 25  # pixels above the player bbox top edge (negative = higher above)
HEALTH_TARGET_COLOR_HSV = [30, 165, 200]  # target color in HSV (H, S, V) — green
HEALTH_TOLERANCE = [30, 105, 90]  # per-channel tolerance (±H, ±S, ±V)
HEALTH_SAVE_INTERVAL = 9000  # save health bar ROI every N frames
FILL_REQ = 0.6

# =========================
# UI BUTTON REGIONS
# =========================
SUPER_REGION = (0.73, 0.77, 0.06, 0.08)
MENU_REGION = (0.8, 0.83, 0.15, 0.15)
UI_SAVE_INTERVAL = HEALTH_SAVE_INTERVAL

# =========================
# UI COLOR DETECTION
# =========================
UI_TOLERANCE = np.array([25, 25, 25])
SUPER_TARGET = np.array([28, 229, 232])
MENU_TARGET_1 = np.array([28, 229, 227])
MENU_TARGET_2 = np.array([115, 208, 252])


def log_menu_color_point(frame, frame_count):
    h, w = frame.shape[:2]

    # 75% X, 50% Y
    px = int(0.75 * w)
    py = int(0.50 * h)

    # Clamp to frame bounds
    px = max(0, min(w - 1, px))
    py = max(0, min(h - 1, py))

    # Read pixel
    bgr = frame[py, px]
    hsv = cv2.cvtColor(np.uint8([[bgr]]), cv2.COLOR_BGR2HSV)[0][0]

    print(
        f"[Frame {frame_count:05d}] MENU COLOR @ (75%,50%): "
        f"BGR={bgr.tolist()} HSV={hsv.tolist()}"
    )

    # Optional: draw a small marker for debugging
    cv2.circle(frame, (px, py), 4, (0, 255, 255), -1)


def make_color_mask(hsv, target):
    lower = np.clip(target - UI_TOLERANCE, 0, 255).astype(np.uint8)
    upper = np.clip(target + UI_TOLERANCE, 0, 255).astype(np.uint8)
    h_low = int(lower[0])
    h_high = int(upper[0])
    if h_low <= h_high:
        return cv2.inRange(hsv, lower, upper)
    mask_low = cv2.inRange(
        hsv,
        np.array([0, lower[1], lower[2]], dtype=np.uint8),
        np.array([h_high, upper[1], upper[2]], dtype=np.uint8)
    )
    mask_high = cv2.inRange(
        hsv,
        np.array([h_low, lower[1], lower[2]], dtype=np.uint8),
        np.array([180, upper[1], upper[2]], dtype=np.uint8)
    )
    return cv2.bitwise_or(mask_low, mask_high)


def detect_super_fill(frame, frame_count):
    h, w = frame.shape[:2]
    x = int(SUPER_REGION[0] * w)
    y = int(SUPER_REGION[1] * h)
    rw = int(SUPER_REGION[2] * w)
    rh = int(SUPER_REGION[3] * h)
    roi = frame[y:y+rh, x:x+rw]
    if roi.size == 0:
        return 0.0
    hsv = cv2.cvtColor(roi, cv2.COLOR_BGR2HSV)
    mask = make_color_mask(hsv, SUPER_TARGET)
    fill = np.count_nonzero(mask) / mask.size
    print(
        f"[Frame {frame_count:05d}] "
        f"SUPER fill={fill:.3f}"
    )
    if frame_count % UI_SAVE_INTERVAL == 0:
        roi_vis = roi.copy()
        roi_vis[mask > 0] = (255, 0, 0)
        cv2.imwrite(
            os.path.join(
                SAVE_DIR,
                f"super_{frame_count:05d}.png"
            ),
            roi_vis
        )
    return float(fill)


def detect_menu_fill(frame, frame_count):
    h, w = frame.shape[:2]
    x = int(MENU_REGION[0] * w)
    y = int(MENU_REGION[1] * h)
    rw = int(MENU_REGION[2] * w)
    rh = int(MENU_REGION[3] * h)
    roi = frame[y:y+rh, x:x+rw]
    if roi.size == 0:
        return 0.0, 0.0
    hsv = cv2.cvtColor(roi, cv2.COLOR_BGR2HSV)
    mask1 = make_color_mask(hsv, MENU_TARGET_1)
    mask2 = make_color_mask(hsv, MENU_TARGET_2)
    fill1 = np.count_nonzero(mask1) / mask1.size
    fill2 = np.count_nonzero(mask2) / mask2.size
    print(
        f"[Frame {frame_count:05d}] "
        f"MENU fill1={fill1:.3f} "
        f"fill2={fill2:.3f}"
    )
    if frame_count % UI_SAVE_INTERVAL == 0:
        roi_vis = roi.copy()

        # Combine masks for visualization
        combined = cv2.bitwise_or(mask1, mask2)
        roi_vis[combined > 0] = (255, 0, 0)

        # --- NEW: draw dots for target colors ---
        # Convert HSV target colors to BGR for display
        t1_bgr = cv2.cvtColor(np.uint8([[MENU_TARGET_1]]), cv2.COLOR_HSV2BGR)[0][0].tolist()
        t2_bgr = cv2.cvtColor(np.uint8([[MENU_TARGET_2]]), cv2.COLOR_HSV2BGR)[0][0].tolist()

        # Dot positions (10px from top-left and top-right)
        cv2.circle(roi_vis, (10, 10), 6, t1_bgr, -1)
        cv2.circle(roi_vis, (roi_vis.shape[1] - 10, 10), 6, t2_bgr, -1)

        cv2.imwrite(
            os.path.join(SAVE_DIR, f"menu_{frame_count:05d}.png"),
            roi_vis
        )

    return float(fill1), float(fill2)


# =========================
# WINDOW REGION
# =========================
def get_window_rect(title):
    hwnd = win32gui.FindWindow(None, title)
    if not hwnd:
        raise Exception(f"Window '{title}' not found.")
    return win32gui.GetWindowRect(hwnd)

# =========================
# HEALTH BAR DETECTION
# =========================
def detect_health_fill(frame, bbox, frame_count):
    x1, y1, x2, y2 = map(int, bbox)
    w = x2 - x1

    # Fixed HEALTH_BAR_WIDTH x HEALTH_BAR_HEIGHT region, centered horizontally on the bbox
    bar_x1 = int(x1 + w * 0.5 - HEALTH_BAR_WIDTH * 0.5)
    bar_x2 = bar_x1 + HEALTH_BAR_WIDTH

    # Y offset above the player bbox top edge
    bar_y2 = int(y1 + HEALTH_BAR_Y_OFFSET)
    bar_y1 = bar_y2 - HEALTH_BAR_HEIGHT

    H, W = frame.shape[:2]
    bar_x1 = max(0, min(W - 1, bar_x1))
    bar_x2 = max(0, min(W, bar_x2))
    bar_y1 = max(0, min(H - 1, bar_y1))
    bar_y2 = max(0, min(H, bar_y2))

    if bar_x2 <= bar_x1 or bar_y2 <= bar_y1:
        return 0.0

    roi = frame[bar_y1:bar_y2, bar_x1:bar_x2]
    if roi.size == 0:
        return 0.0

    hsv = cv2.cvtColor(roi, cv2.COLOR_BGR2HSV)

    # Log the HSV of the middle pixel
    mid_y, mid_x = hsv.shape[0] // 2, hsv.shape[1] // 2
    mid_hsv = hsv[mid_y, mid_x]
    print(f"[Frame {frame_count:05d}] Health ROI mid pixel HSV: H={mid_hsv[0]} S={mid_hsv[1]} V={mid_hsv[2]}")

    # Single target color + per-channel tolerance
    target = np.array(HEALTH_TARGET_COLOR_HSV)
    tol = np.array(HEALTH_TOLERANCE)
    lower_color = np.clip(target - tol, 0, 255).astype(np.uint8)
    upper_color = np.clip(target + tol, 0, 255).astype(np.uint8)

    # Handle hue wraparound (H channel wraps at 180 in OpenCV)
    h_low = int(lower_color[0])
    h_high = int(upper_color[0])

    if h_low <= h_high:
        # Normal range — no wraparound
        mask = cv2.inRange(hsv, lower_color, upper_color)
    else:
        # Hue wraps around 0/180 boundary — split into two ranges
        mask_low = cv2.inRange(
            hsv,
            np.array([0, lower_color[1], lower_color[2]], dtype=np.uint8),
            np.array([h_low, upper_color[1], upper_color[2]], dtype=np.uint8),
        )
        mask_high = cv2.inRange(
            hsv,
            np.array([h_high, lower_color[1], lower_color[2]], dtype=np.uint8),
            np.array([180, upper_color[1], upper_color[2]], dtype=np.uint8),
        )
        mask = cv2.bitwise_or(mask_low, mask_high)

    # Proportion of pixels matching the configured color
    fill = np.count_nonzero(mask > 0) / mask.size / FILL_REQ + 0.06

    # Save the health bar ROI every HEALTH_SAVE_INTERVAL frames
    # with detected health-color pixels highlighted in bright blue
    if frame_count % HEALTH_SAVE_INTERVAL == 0:
        roi_vis = roi.copy()
        roi_vis[mask > 0] = (255, 100, 0)  # bright blue (BGR) on matched pixels
        cv2.imwrite(
            os.path.join(SAVE_DIR, f"health_roi_{frame_count:05d}.png"),
            roi_vis
        )

    # Debug visualization
    cv2.rectangle(
        frame, (bar_x1, bar_y1), (bar_x2, bar_y2), (255, 255, 0), 2
    )
    cv2.putText(
        frame, f"{fill:.2f}",
        (bar_x1, bar_y1 - 4),
        cv2.FONT_HERSHEY_SIMPLEX, 0.5, (255, 255, 0), 1
    )

    return float(np.clip(fill, 0.0, 1.0))

# =========================
# INITIALIZATION
# =========================
print("Loading YOLO model...")
model2 = YOLO(MODEL2_PATH).to("cuda")
model2.overrides["verbose"] = False

print("Creating tracker...")
tracker = create_tracker(
    "bytetrack", TRACKER_CFG, device="cuda"
)

# TCP
print(f"Starting TCP server at {HOST}:{PORT}")
server_socket = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
server_socket.bind((HOST, PORT))
server_socket.listen(1)
conn, addr = server_socket.accept()
print(f"Connected by {addr}")

# DXCam
region = get_window_rect(WINDOW_TITLE)
print(f"Capturing region: {region}")
camera = dxcam.create(output_idx=0)
camera.start(region=region, target_fps=50)

# =========================
# MAIN LOOP
# =========================
frame_count = 0
print("Starting main loop...")

try:
    while True:
        loop_start = time.time()

        # =========================
        # CAPTURE
        # =========================
        clean_frame = camera.get_latest_frame()
        if clean_frame is None:
            time.sleep(0.005)
            continue

        frame = cv2.cvtColor(
            clean_frame.copy(), cv2.COLOR_RGBA2BGR
        )

        # =========================
        # INFERENCE
        # =========================
        results2 = model2(
            frame, verbose=False, conf=0.1
        )[0]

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
                bullet_detections.append([
                    x1, y1, x2, y2, conf, cls
                ])
            else:
                detections.append([
                    x1, y1, x2, y2, conf, cls
                ])

        print(f"[Frame {frame_count:05d}] Classes: {class_counts}")

        # =========================
        # TRACKING
        # =========================
        dets_array = (
            np.array(detections) if detections else np.empty((0, 6))
        )
        tracks = tracker.update(dets_array, frame)

        # =========================
        # VISUALIZATION
        # =========================
        font = cv2.FONT_HERSHEY_SIMPLEX
        for track in tracks:
            x1, y1, x2, y2 = map(int, track[:4])
            label = int(track[6])
            conf = float(track[5])
            color = (
                (0, 255, 0) if label == 0
                else (0, 0, 255)
            )
            cv2.rectangle(
                frame, (x1, y1), (x2, y2), color, 2
            )
            cv2.putText(
                frame, f"{conf*100:.1f}%",
                (x1, y1 - 5), font, 0.5, color, 1
            )

        # bullets
        for bullet in bullet_detections:
            x1, y1, x2, y2 = map(int, bullet[:4])
            cv2.rectangle(
                frame, (x1, y1), (x2, y2), (0, 165, 255), 2
            )

        # =========================
        # PACKET BUILD
        # =========================
        frame_data = []

        for track in tracks:
            cls = int(track[6])
            bbox = [
                float(track[0]), float(track[1]),
                float(track[2]), float(track[3])
            ]
            obj = {
                "id": int(track[4]),
                "bbox": bbox,
                "label": cls,
                "confidence": float(track[5]),
                "linger": class_linger.get(cls, 1.0)
            }
            frame_data.append(obj)

        # bullets
        for i, bullet in enumerate(bullet_detections):
            cls = int(bullet[5])
            bullet_id = frame_count * 1000 + i
            frame_data.append({
                "id": bullet_id,
                "bbox": [
                    float(bullet[0]), float(bullet[1]),
                    float(bullet[2]), float(bullet[3])
                ],
                "label": cls,
                "confidence": float(bullet[4]),
                "linger": class_linger.get(cls, 0.1)
            })

        # =========================
        # PLAYER HEALTH (independent of bboxes)
        # =========================
        player_fill = 0.0
        for track in tracks:
            if int(track[6]) == 0:
                player_fill = detect_health_fill(frame, track[:4], frame_count)
                print(f"[Frame {frame_count:05d}] Health fill: {player_fill:.3f}")
                break

        # =========================
        # UI BUTTON LOGGING
        # =========================
        super_fill = detect_super_fill(
            frame, frame_count
        )
        menu_fill1, menu_fill2 = detect_menu_fill(
            frame, frame_count
        )
        log_menu_color_point(frame, frame_count)
    
        # =========================
        # SEND TO UNITY
        # =========================
        window_w = region[2] - region[0]
        window_h = region[3] - region[1]
        packet = {
            "window": [window_w, window_h],
            "bboxes": frame_data,
            "health": player_fill,
            "superAvailable": super_fill,
            "menuFill1": menu_fill1,
            "menuFill2": menu_fill2
        }
        conn.sendall(
            json.dumps(packet).encode() + b"\n"
        )

        # =========================
        # SAVE FRAME
        # =========================
        if frame_count % 300 == 0:
            cv2.imwrite(
                os.path.join(
                    SAVE_DIR, f"frame_{frame_count:05d}.png"
                ),
                frame
            )

        frame_count += 1
        time.sleep(0.001)

except BrokenPipeError:
    print("Unity disconnected.")
finally:
    camera.stop()
    conn.close()
    server_socket.close()
    print("Server shut down.")
