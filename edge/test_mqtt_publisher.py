import json
import time
import random
from datetime import datetime
import paho.mqtt.client as mqtt


MQTT_BROKER = "localhost"
MQTT_PORT = 1883
MQTT_TOPIC = "defect_detection/alerts"

DEFECT_CLASSES = ["scratch", "dent", "crack", "stain", "deformation"]
DEVICE_ID = "test_device_001"


def on_connect(client, userdata, flags, rc):
    if rc == 0:
        print("MQTT 连接成功")
    else:
        print(f"MQTT 连接失败，错误码: {rc}")


def publish_test_message(client):
    defect_class = random.choice(DEFECT_CLASSES)
    confidence = round(random.uniform(0.5, 0.99), 2)
    timestamp = datetime.now()
    
    message = {
        "image_path": f"../captured_images/defect_{timestamp.strftime('%Y%m%d_%H%M%S')}.jpg",
        "confidence": confidence,
        "class_name": defect_class,
        "timestamp": timestamp.isoformat(),
        "device_id": DEVICE_ID
    }
    
    result = client.publish(
        MQTT_TOPIC,
        json.dumps(message, ensure_ascii=False),
        qos=1
    )
    
    if result.rc == mqtt.MQTT_ERR_SUCCESS:
        print(f"发送消息: {defect_class} (置信度: {confidence:.2f})")
    else:
        print(f"发送失败，错误码: {result.rc}")


def main():
    client = mqtt.Client("test_publisher")
    client.on_connect = on_connect
    
    print(f"连接到 MQTT Broker: {MQTT_BROKER}:{MQTT_PORT}")
    client.connect(MQTT_BROKER, MQTT_PORT, 60)
    client.loop_start()
    
    print("\n开始发送测试消息...")
    print("按 Ctrl+C 停止\n")
    
    try:
        while True:
            publish_test_message(client)
            time.sleep(3)
    except KeyboardInterrupt:
        print("\n停止发送")
    finally:
        client.loop_stop()
        client.disconnect()
        print("MQTT 连接已断开")


if __name__ == "__main__":
    main()
