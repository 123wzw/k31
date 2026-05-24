import json
import time
import os
from datetime import datetime
from pathlib import Path

import cv2
import torch
import numpy as np
import paho.mqtt.client as mqtt


class EdgeDevice:
    def __init__(self, config_path="../config/settings.json"):
        with open(config_path, 'r', encoding='utf-8') as f:
            self.config = json.load(f)
        
        self.edge_config = self.config['edge']
        self.mqtt_config = self.config['mqtt']
        
        self.image_save_path = Path(self.edge_config['image_save_path'])
        self.image_save_path.mkdir(parents=True, exist_ok=True)
        
        self.model = None
        self.cap = None
        self.mqtt_client = None
        
        self._init_model()
        self._init_camera()
        self._init_mqtt()
    
    def _init_model(self):
        print("正在加载 YOLOv5 模型...")
        model_path = self.edge_config['model_path']
        
        if os.path.exists(model_path):
            self.model = torch.hub.load('ultralytics/yolov5', 'custom', 
                                       path=model_path, 
                                       device=self.edge_config['device'])
        else:
            print(f"未找到自定义模型 {model_path}，使用预训练模型 yolov5s")
            self.model = torch.hub.load('ultralytics/yolov5', 'yolov5s', 
                                       device=self.edge_config['device'])
        
        self.model.conf = self.edge_config['confidence_threshold']
        print("模型加载完成")
    
    def _init_camera(self):
        print("正在初始化摄像头...")
        self.cap = cv2.VideoCapture(self.edge_config['camera_index'])
        if not self.cap.isOpened():
            raise Exception("无法打开摄像头")
        print("摄像头初始化完成")
    
    def _init_mqtt(self):
        print("正在连接 MQTT 服务器...")
        self.mqtt_client = mqtt.Client("edge_device")
        if self.mqtt_config['username']:
            self.mqtt_client.username_pw_set(
                self.mqtt_config['username'], 
                self.mqtt_config['password']
            )
        
        self.mqtt_client.on_connect = self._on_mqtt_connect
        self.mqtt_client.connect(
            self.mqtt_config['broker'],
            self.mqtt_config['port'],
            self.mqtt_config['keepalive']
        )
        self.mqtt_client.loop_start()
    
    def _on_mqtt_connect(self, client, userdata, flags, rc):
        if rc == 0:
            print("MQTT 连接成功")
        else:
            print(f"MQTT 连接失败，错误码: {rc}")
    
    def _save_image(self, image, timestamp):
        filename = f"defect_{timestamp.strftime('%Y%m%d_%H%M%S_%f')}.jpg"
        filepath = self.image_save_path / filename
        cv2.imwrite(str(filepath), image)
        return str(filepath)
    
    def _send_mqtt_message(self, image_path, confidence, class_name, timestamp):
        message = {
            "image_path": image_path,
            "confidence": float(confidence),
            "class_name": class_name,
            "timestamp": timestamp.isoformat(),
            "device_id": "raspberry_pi_001"
        }
        
        result = self.mqtt_client.publish(
            self.mqtt_config['topic'],
            json.dumps(message, ensure_ascii=False),
            qos=1
        )
        
        if result.rc == mqtt.MQTT_ERR_SUCCESS:
            print(f"MQTT 消息已发送: {class_name} (置信度: {confidence:.2f})")
        else:
            print(f"MQTT 消息发送失败，错误码: {result.rc}")
    
    def detect_defects(self, image):
        results = self.model(image)
        
        defects = []
        if len(results.pred[0]) > 0:
            for pred in results.pred[0]:
                class_id = int(pred[5])
                confidence = float(pred[4])
                class_name = self.model.names[class_id]
                
                if class_name.lower() in [c.lower() for c in self.edge_config['defect_classes']] or \
                   len(self.edge_config['defect_classes']) == 0:
                    defects.append({
                        'class_name': class_name,
                        'confidence': confidence,
                        'bbox': pred[:4].tolist()
                    })
        
        return defects, results
    
    def draw_detections(self, image, results):
        return np.squeeze(results.render())
    
    def run(self):
        print("边缘设备开始运行...")
        print(f"检测间隔: {self.edge_config['capture_interval']} 秒")
        print(f"置信度阈值: {self.edge_config['confidence_threshold']}")
        print("按 'q' 键退出")
        
        try:
            while True:
                ret, frame = self.cap.read()
                if not ret:
                    print("无法读取帧")
                    break
                
                defects, results = self.detect_defects(frame)
                
                if defects:
                    timestamp = datetime.now()
                    annotated_frame = self.draw_detections(frame.copy(), results)
                    image_path = self._save_image(annotated_frame, timestamp)
                    
                    for defect in defects:
                        self._send_mqtt_message(
                            image_path,
                            defect['confidence'],
                            defect['class_name'],
                            timestamp
                        )
                else:
                    annotated_frame = frame
                
                cv2.imshow('Edge Device - Live Detection', annotated_frame)
                
                if cv2.waitKey(1) & 0xFF == ord('q'):
                    break
                
                time.sleep(self.edge_config['capture_interval'])
        
        except KeyboardInterrupt:
            print("\n检测被用户中断")
        finally:
            self.cleanup()
    
    def cleanup(self):
        print("正在清理资源...")
        if self.cap:
            self.cap.release()
        cv2.destroyAllWindows()
        if self.mqtt_client:
            self.mqtt_client.loop_stop()
            self.mqtt_client.disconnect()
        print("资源清理完成")


if __name__ == "__main__":
    device = EdgeDevice()
    device.run()
