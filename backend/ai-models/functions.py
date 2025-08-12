import cv2
import numpy as np
import mediapipe as mp
import time
import math
from skimage.feature import local_binary_pattern
from ultralytics import YOLO
import logging
import sounddevice as sd
import numpy as np
import asyncio

logging.basicConfig(level=logging.INFO)
logger = logging.getLogger(__name__)


# ======================= LIVENESS DETECTOR ==========================
class LivenessDetector:
    LEFT_EYE = [33, 160, 158, 133, 153, 144]
    RIGHT_EYE = [362, 385, 387, 263, 373, 380]
    EAR_THRESH = 0.21
    MOVEMENT_THRESHOLD = 3  # pixels
    SESSION_RESET_TIME = 40  # seconds
    LBP_RADIUS = 1
    LBP_POINTS = 8 * LBP_RADIUS
    TEXTURE_THRESHOLD = 0.15
    INITIAL_PERIOD = 15  # seconds
    MIN_BLINKS_REQUIRED = 1  # minimum blinks required

    def __init__(self):
        self.blink_state = False
        self.movement_history = []
        self.blink_session_count = 0
        self.movement_count = 0
        self.mp_face_mesh = mp.solutions.face_mesh
        self.face_mesh = self.mp_face_mesh.FaceMesh(refine_landmarks=True, max_num_faces=1)

    def eye_aspect_ratio(self, landmarks, eye_indices):
        points = np.array([landmarks[i] for i in eye_indices])
        A = np.linalg.norm(points[1] - points[5])
        B = np.linalg.norm(points[2] - points[4])
        C = np.linalg.norm(points[0] - points[3])
        return (A + B) / (2.0 * C) if C != 0 else 0

    def lbp_texture_score(self, face_gray):
        lbp = local_binary_pattern(face_gray, self.LBP_POINTS, self.LBP_RADIUS, method='uniform')
        hist, _ = np.histogram(lbp.ravel(), bins=np.arange(0, self.LBP_POINTS + 3), range=(0, self.LBP_POINTS + 2))
        hist = hist.astype("float")
        hist /= (hist.sum() + 1e-7)
        uniform_score = hist[0]
        return uniform_score

    def process(self, frame, elapsed_time, session_data):
        rgb = cv2.cvtColor(frame, cv2.COLOR_BGR2RGB)
        results = self.face_mesh.process(rgb)
        h, w, _ = frame.shape
        movement_detected = False
        texture_score = 1.0

        if results.multi_face_landmarks:
            face_landmarks = results.multi_face_landmarks[0]
            landmarks = np.array([(int(l.x * w), int(l.y * h)) for l in face_landmarks.landmark])

            # Head movement
            nose = landmarks[1]
            if session_data['movement_history']:
                movement = np.linalg.norm(np.array(nose) - np.array(session_data['movement_history'][-1]))
                if movement > self.MOVEMENT_THRESHOLD:
                    movement_detected = True
                    session_data['movement_count'] += 1
                session_data['movement_history'].append(nose)
                if len(session_data['movement_history']) > 10:
                    session_data['movement_history'].pop(0)
            else:
                session_data['movement_history'].append(nose)

            # Blink detection
            left_ear = self.eye_aspect_ratio(landmarks, self.LEFT_EYE)
            right_ear = self.eye_aspect_ratio(landmarks, self.RIGHT_EYE)
            ear = (left_ear + right_ear) / 2.0

            if ear < self.EAR_THRESH:
                if not session_data['blink_state']:
                    session_data['blink_state'] = True
            else:
                if session_data['blink_state']:
                    session_data['blink_session_count'] += 1
                    session_data['blink_state'] = False

            # Texture analysis (eye region)
            x, y, w_eye, h_eye = cv2.boundingRect(np.array([landmarks[i] for i in self.LEFT_EYE + self.RIGHT_EYE]))
            face_gray = cv2.cvtColor(frame[y:y+h_eye, x:x+w_eye], cv2.COLOR_BGR2GRAY)
            face_gray = cv2.resize(face_gray, (64, 64))
            texture_score = self.lbp_texture_score(face_gray)

            return True, movement_detected, texture_score
        else:
            return False, False, 1.0

    def get_liveness_label(self, face_found, elapsed_time, session_data):
        if not face_found:
            return "no_face"
        elif elapsed_time < self.INITIAL_PERIOD:
            return "real_person"
        elif session_data['blink_session_count'] >= self.MIN_BLINKS_REQUIRED:
            return "real_person"
        else:
            return "spoof"

    def reset_session(self, session_data):
        session_data['blink_session_count'] = 0
        session_data['movement_count'] = 0
        session_data['movement_history'] = []

# ======================= FACE TILT DETECTOR =========================
class FaceTiltDetector:
    def __init__(self):
        self.face_mesh = mp.solutions.face_mesh.FaceMesh(refine_landmarks=True)
        self.LANDMARK_IDS = {
            "nose_tip": 1, "left_eye": 33, "right_eye": 263,
            "mouth_left": 61, "mouth_right": 291, "chin": 199
        }
        self.FACE_3D_MODEL_POINTS = np.array([
            (0.0, 0.0, 0.0), (-30.0, -30.0, -30.0), (30.0, -30.0, -30.0),
            (-25.0, 30.0, -30.0), (25.0, 30.0, -30.0), (0.0, 60.0, -50.0)
        ], dtype=np.float64)
        self.tilt_ratio_threshold = 0.25
        self.pitch_threshold = 30

    def detect(self, frame):
        h, w, _ = frame.shape
        rgb = cv2.cvtColor(frame, cv2.COLOR_BGR2RGB)
        results = self.face_mesh.process(rgb)
        head_tilted, head_pitch_exceeded, face_found = False, False, False

        if results.multi_face_landmarks:
            face_found = True
            face = results.multi_face_landmarks[0].landmark
            face_2d = np.array([
                (face[self.LANDMARK_IDS["nose_tip"]].x * w, face[self.LANDMARK_IDS["nose_tip"]].y * h),
                (face[self.LANDMARK_IDS["left_eye"]].x * w, face[self.LANDMARK_IDS["left_eye"]].y * h),
                (face[self.LANDMARK_IDS["right_eye"]].x * w, face[self.LANDMARK_IDS["right_eye"]].y * h),
                (face[self.LANDMARK_IDS["mouth_left"]].x * w, face[self.LANDMARK_IDS["mouth_left"]].y * h),
                (face[self.LANDMARK_IDS["mouth_right"]].x * w, face[self.LANDMARK_IDS["mouth_right"]].y * h),
                (face[self.LANDMARK_IDS["chin"]].x * w, face[self.LANDMARK_IDS["chin"]].y * h)
            ], dtype=np.float64)
            focal_length = w
            cam_matrix = np.array([[focal_length, 0, w/2], [0, focal_length, h/2], [0, 0, 1]])
            dist_coeffs = np.zeros((4, 1))
            success, rotation_vector, _ = cv2.solvePnP(
                self.FACE_3D_MODEL_POINTS, face_2d, cam_matrix, dist_coeffs)
            if success:
                rotation_mat, _ = cv2.Rodrigues(rotation_vector)
                pitch = math.degrees(math.asin(-rotation_mat[1][2]))
                if abs(pitch) > self.pitch_threshold:
                    head_pitch_exceeded = True
            left_iris_x = face[474].x * w
            right_iris_x = face[469].x * w
            iris_distance = abs(left_iris_x - right_iris_x)
            left_face_x = face[234].x * w
            right_face_x = face[454].x * w
            face_width = abs(right_face_x - left_face_x)
            tilt_ratio = iris_distance / face_width if face_width != 0 else 0
            if tilt_ratio < self.tilt_ratio_threshold:
                head_tilted = True
        return face_found, head_tilted or head_pitch_exceeded

# ======================= OBJECT DETECTOR ============================
class ObjectDetector:
    def __init__(self):
        self.model = YOLO("yolov8n.pt")

    def detect(self, frame):
        results = self.model(frame)[0]
        person_count = 0
        phone_detected = False
        for box in results.boxes:
            cls = int(box.cls[0])
            label = self.model.names[cls]
            conf = float(box.conf[0])
            if label == "person" and conf > 0.5:
                person_count += 1
            elif label == "cell phone" and conf > 0.5:
                phone_detected = True
        return person_count, phone_detected

# ===================== MAIN ANALYSIS FUNCTION =======================

class ProctoringAnalyzer:
    """
    Each user should be given a separate instance of ProctoringAnalyzer.
    """
    def __init__(self):
        self.face_tilt = FaceTiltDetector()
        self.object_detector = ObjectDetector()
        self.liveness_detector = LivenessDetector()
        self.start_time = time.time()
        # Session data is isolated for each user/instance
        self.session_data = {
            'blink_session_count': 0,
            'movement_count': 0,
            'movement_history': [],
            'blink_state': False
        }

    def analyze_frame(self, frame):
        # Elapsed time for session-based checks (e.g., for the first N seconds)
        elapsed_time = time.time() - self.start_time

        # Object detection (people, phone)
        person_count, phone_detected = self.object_detector.detect(frame)

        # Face tilt detection
        face_found, head_wrong = self.face_tilt.detect(frame)

        # Liveness detection
        face_present, movement_detected, texture_score = self.liveness_detector.process(frame, elapsed_time, self.session_data)
        liveness_label = self.liveness_detector.get_liveness_label(face_present, elapsed_time, self.session_data)

        logger.info(f"Analysis: person_count={person_count}, phone_detected={phone_detected}, face_found={face_found}, head_wrong={head_wrong}, face_present={face_present}, liveness_label={liveness_label}")

        # Violation Prioritization
        if person_count > 1:
            logger.info("Violation detected: multiple_people_detected")
            return {"violation": "multiple_people_detected"}
        elif phone_detected:
            logger.info("Violation detected: phone_detected")
            return {"violation": "phone_detected"}
        elif not face_found:
            logger.info("Violation detected: no_face_detected")
            return {"violation": "no_face_detected"}
        # elif head_wrong:
        #     logger.info("Violation detected: head_turned_or_tilted")
        #     return {"violation": "head_turned_or_tilted"}
        # elif liveness_label == "spoof":
        #     return {"violation": "spoof_attempt"}
        else:
            logger.info("No violation detected")
            return {"violation": None}

    def reset(self):
        self.liveness_detector.reset_session(self.session_data)
        self.start_time = time.time()

# ======================= VOICE MONITOR ============================
class VoiceMonitor:
    """
    Voice monitoring class for detecting loud voices during exams.
    Only active for Round 1 (aptitude tests).
    """
    REFERENCE_THRESHOLD = 106.27  # avg amplitude from "real voice.wav"
    SAMPLE_RATE = 48000           # Hz
    CHUNK_DURATION = 1            # check every 1 second
    MAX_STREAK = 2                # trigger error after 2 loud seconds

    def __init__(self, websocket, user_id, users_collection, round_violation_counts):
        self.websocket = websocket
        self.user_id = user_id
        self.users_collection = users_collection
        self.round_violation_counts = round_violation_counts
        
        self.is_monitoring = False
        self.stream = None
        self.pending_violation = None

    def callback(self, indata, frames, time, status):
        """Callback function for sounddevice to process audio chunks"""
        if status:
            logger.error(f"Audio callback status: {status}")
            return

        # Convert audio input to flat array (same as exp-1.py)
        data = indata[:, 0]
        amplitude = np.mean(np.abs(data)) * 32768  # scale to 16-bit range
        
        if amplitude > self.REFERENCE_THRESHOLD:
            logger.warning(f"❌ Loud voice detected for user {self.user_id}! Amplitude: {amplitude:.2f}")

            # Store violation data to be sent later (triggered immediately)
            self.pending_violation = {
                "type": "voice_violation",
                "violation": "loud_voice",
                "amplitude": amplitude,
                "threshold": self.REFERENCE_THRESHOLD,
                "message": f"Voice too loud! (Amplitude: {amplitude:.2f})"
            }
            logger.error(f"🚨 ERROR: User {self.user_id} voice exceeded allowed loudness!")
        else:
            # Normal voice level
            self.pending_violation = {
                "type": "amplitude_update",
                "amplitude": amplitude,
                "threshold": self.REFERENCE_THRESHOLD,
                "message": f"Voice level normal (Amplitude: {amplitude:.2f})"
            }


    def start_monitoring(self):
        """Start voice monitoring"""
        if not self.is_monitoring:
            try:
                self.stream = sd.InputStream(
                    callback=self.callback,
                    channels=1,
                    samplerate=self.SAMPLE_RATE,
                    blocksize=int(self.SAMPLE_RATE * self.CHUNK_DURATION)
                )
                self.stream.start()
                self.is_monitoring = True
                logger.info(f"Voice monitoring started for user {self.user_id}")
            except Exception as e:
                logger.error(f"Error starting voice monitoring for user {self.user_id}: {e}")

    def stop_monitoring(self):
        """Stop voice monitoring"""
        if self.is_monitoring and self.stream:
            try:
                self.stream.stop()
                self.stream.close()
                self.is_monitoring = False
                
                self.pending_violation = None
                logger.info(f"Voice monitoring stopped for user {self.user_id}")
            except Exception as e:
                logger.error(f"Error stopping voice monitoring for user {self.user_id}: {e}")

    async def send_pending_violation(self):
        """Send any pending violation to the frontend and update database"""
        if self.pending_violation:
            try:
                # If it's a voice violation, update the violation count
                if self.pending_violation.get("type") == "voice_violation" and self.pending_violation.get("violation"):
                    # Get current round (default to round_1 for voice monitoring)
                    current_round = "round_1"
                    
                    # Increase violation count for the round
                    self.round_violation_counts[current_round] += 1
                    current_violation_count = self.round_violation_counts[current_round]
                    
                    # Update MongoDB with round-specific violation count
                    from bson import ObjectId
                    update_field = f"violation_counts.{current_round}"
                    await self.users_collection.update_one(
                        {"_id": ObjectId(self.user_id)},
                        {"$set": {update_field: current_violation_count}}
                    )
                    
                    # Add violation count info to the message
                    self.pending_violation.update({
                        "count": current_violation_count,
                        "round": current_round,
                        "total_violations": sum(self.round_violation_counts.values())
                    })
                    
                    logger.info(f"Voice violation recorded for user {self.user_id}, round {current_round}, count: {current_violation_count}")
                
                await self.websocket.send_json(self.pending_violation)
                self.pending_violation = None
            except Exception as e:
                logger.error(f"Error sending pending violation for user {self.user_id}: {e}")
