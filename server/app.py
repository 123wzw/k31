import json
import os
import shutil
import subprocess
from datetime import datetime
from pathlib import Path
from threading import Thread, Lock

import paho.mqtt.client as mqtt
from flask import Flask, jsonify, request, send_from_directory
from flask_cors import CORS
import sqlite3


app = Flask(__name__)
CORS(app)

BASE_DIR = Path(__file__).parent
CONFIG_PATH = BASE_DIR / '../config/settings.json'

with open(CONFIG_PATH, 'r', encoding='utf-8') as f:
    CONFIG = json.load(f)

SERVER_CONFIG = CONFIG['server']
MQTT_CONFIG = CONFIG['mqtt']

DB_PATH = BASE_DIR / SERVER_CONFIG['database_path']
IMAGE_STORE_PATH = BASE_DIR / SERVER_CONFIG['image_store_path']
IMAGE_STORE_PATH.mkdir(parents=True, exist_ok=True)

RETRAIN_SCRIPT_PATH = BASE_DIR / 'retrain_model.py'
MODELS_DIR = BASE_DIR / '../models'
MODELS_DIR.mkdir(parents=True, exist_ok=True)

_retrain_lock = Lock()
_is_retraining = False


def init_database():
    conn = sqlite3.connect(DB_PATH)
    cursor = conn.cursor()
    
    cursor.execute('''
        CREATE TABLE IF NOT EXISTS defects (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            image_path TEXT NOT NULL,
            confidence REAL NOT NULL,
            class_name TEXT NOT NULL,
            timestamp TEXT NOT NULL,
            device_id TEXT NOT NULL,
            is_false_positive INTEGER DEFAULT 0,
            created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP
        )
    ''')
    
    try:
        cursor.execute('ALTER TABLE defects ADD COLUMN is_false_positive INTEGER DEFAULT 0')
    except sqlite3.OperationalError:
        pass
    
    conn.commit()
    conn.close()
    print("数据库初始化完成")


def save_defect_to_db(data):
    conn = sqlite3.connect(DB_PATH)
    cursor = conn.cursor()
    
    cursor.execute('''
        INSERT INTO defects (image_path, confidence, class_name, timestamp, device_id)
        VALUES (?, ?, ?, ?, ?)
    ''', (
        data['image_path'],
        data['confidence'],
        data['class_name'],
        data['timestamp'],
        data['device_id']
    ))
    
    conn.commit()
    defect_id = cursor.lastrowid
    conn.close()
    
    return defect_id


def copy_image_to_storage(original_path):
    if not os.path.exists(original_path):
        return None
    
    filename = os.path.basename(original_path)
    dest_path = IMAGE_STORE_PATH / filename
    
    try:
        shutil.copy2(original_path, dest_path)
        return str(dest_path)
    except Exception as e:
        print(f"图片复制失败: {e}")
        return None


class MQTTSubscriber:
    def __init__(self):
        self.client = mqtt.Client("server_subscriber")
        
        if MQTT_CONFIG['username']:
            self.client.username_pw_set(
                MQTT_CONFIG['username'],
                MQTT_CONFIG['password']
            )
        
        self.client.on_connect = self.on_connect
        self.client.on_message = self.on_message
        
    def on_connect(self, client, userdata, flags, rc):
        if rc == 0:
            print("MQTT 连接成功")
            client.subscribe(MQTT_CONFIG['topic'], qos=1)
            print(f"已订阅主题: {MQTT_CONFIG['topic']}")
        else:
            print(f"MQTT 连接失败，错误码: {rc}")
    
    def on_message(self, client, userdata, msg):
        try:
            payload = msg.payload.decode('utf-8')
            data = json.loads(payload)
            
            print(f"\n收到缺陷检测消息:")
            print(f"  类别: {data['class_name']}")
            print(f"  置信度: {data['confidence']:.2f}")
            print(f"  时间: {data['timestamp']}")
            print(f"  设备: {data['device_id']}")
            print(f"  图片: {data['image_path']}")
            
            stored_path = copy_image_to_storage(data['image_path'])
            if stored_path:
                data['image_path'] = stored_path
            
            defect_id = save_defect_to_db(data)
            print(f"  已保存到数据库，ID: {defect_id}")
            
        except Exception as e:
            print(f"处理消息时出错: {e}")
    
    def start(self):
        try:
            self.client.connect(
                MQTT_CONFIG['broker'],
                MQTT_CONFIG['port'],
                MQTT_CONFIG['keepalive']
            )
            self.client.loop_start()
        except Exception as e:
            print(f"MQTT 启动失败: {e}")


@app.route('/')
def index():
    return jsonify({
        'message': '缺陷检测服务器 API',
        'endpoints': {
            'GET /api/defects': '获取所有缺陷记录',
            'GET /api/defects/<id>': '获取指定缺陷记录',
            'GET /api/defects/stats': '获取统计数据',
            'GET /api/images/<filename>': '获取缺陷图片',
            'PUT /api/defects/<id>/false-positive': '标记误报',
            'GET /api/retrain/status': '获取重训练状态',
            'POST /api/retrain/start': '启动模型重训练'
        }
    })


@app.route('/api/defects', methods=['GET'])
def get_defects():
    page = request.args.get('page', 1, type=int)
    per_page = request.args.get('per_page', 20, type=int)
    class_name = request.args.get('class', None, type=str)
    
    offset = (page - 1) * per_page
    
    conn = sqlite3.connect(DB_PATH)
    conn.row_factory = sqlite3.Row
    cursor = conn.cursor()
    
    query = 'SELECT * FROM defects'
    params = []
    
    if class_name:
        query += ' WHERE class_name = ?'
        params.append(class_name)
    
    query += ' ORDER BY created_at DESC LIMIT ? OFFSET ?'
    params.extend([per_page, offset])
    
    cursor.execute(query, params)
    rows = cursor.fetchall()
    
    cursor.execute('SELECT COUNT(*) as count FROM defects')
    total = cursor.fetchone()['count']
    
    conn.close()
    
    defects = []
    for row in rows:
        defects.append({
            'id': row['id'],
            'image_path': row['image_path'],
            'confidence': row['confidence'],
            'class_name': row['class_name'],
            'timestamp': row['timestamp'],
            'device_id': row['device_id'],
            'is_false_positive': bool(row['is_false_positive']),
            'created_at': row['created_at']
        })
    
    return jsonify({
        'defects': defects,
        'pagination': {
            'page': page,
            'per_page': per_page,
            'total': total,
            'total_pages': (total + per_page - 1) // per_page
        }
    })


@app.route('/api/defects/<int:defect_id>', methods=['GET'])
def get_defect(defect_id):
    conn = sqlite3.connect(DB_PATH)
    conn.row_factory = sqlite3.Row
    cursor = conn.cursor()
    
    cursor.execute('SELECT * FROM defects WHERE id = ?', (defect_id,))
    row = cursor.fetchone()
    
    conn.close()
    
    if row is None:
        return jsonify({'error': '缺陷记录不存在'}), 404
    
    return jsonify({
        'id': row['id'],
        'image_path': row['image_path'],
        'confidence': row['confidence'],
        'class_name': row['class_name'],
        'timestamp': row['timestamp'],
        'device_id': row['device_id'],
        'is_false_positive': bool(row['is_false_positive']),
        'created_at': row['created_at']
    })


@app.route('/api/defects/stats', methods=['GET'])
def get_stats():
    conn = sqlite3.connect(DB_PATH)
    conn.row_factory = sqlite3.Row
    cursor = conn.cursor()
    
    cursor.execute('SELECT COUNT(*) as total FROM defects')
    total = cursor.fetchone()['total']
    
    cursor.execute('''
        SELECT class_name, COUNT(*) as count
        FROM defects
        GROUP BY class_name
        ORDER BY count DESC
    ''')
    by_class = [{'class': row['class_name'], 'count': row['count']} for row in cursor.fetchall()]
    
    cursor.execute('''
        SELECT DATE(created_at) as date, COUNT(*) as count
        FROM defects
        GROUP BY DATE(created_at)
        ORDER BY date DESC
        LIMIT 7
    ''')
    by_date = [{'date': row['date'], 'count': row['count']} for row in cursor.fetchall()]
    
    conn.close()
    
    return jsonify({
        'total': total,
        'by_class': by_class,
        'recent_trend': by_date
    })


@app.route('/api/images/<filename>', methods=['GET'])
def get_image(filename):
    return send_from_directory(IMAGE_STORE_PATH, filename)


@app.route('/api/defects/<int:defect_id>/false-positive', methods=['PUT'])
def mark_false_positive(defect_id):
    try:
        data = request.get_json() or {}
        is_false_positive = data.get('value', True)
        
        conn = sqlite3.connect(DB_PATH)
        cursor = conn.cursor()
        
        cursor.execute('SELECT * FROM defects WHERE id = ?', (defect_id,))
        if cursor.fetchone() is None:
            conn.close()
            return jsonify({'error': '缺陷记录不存在'}), 404
        
        cursor.execute(
            'UPDATE defects SET is_false_positive = ? WHERE id = ?',
            (1 if is_false_positive else 0, defect_id)
        )
        conn.commit()
        conn.close()
        
        print(f"缺陷记录 {defect_id} 已标记为{'误报' if is_false_positive else '正常'}")
        
        return jsonify({
            'success': True,
            'id': defect_id,
            'is_false_positive': is_false_positive
        })
    except Exception as e:
        return jsonify({'error': str(e)}), 500


@app.route('/api/retrain/status', methods=['GET'])
def get_retrain_status():
    global _is_retraining
    return jsonify({
        'is_retraining': _is_retraining
    })


@app.route('/api/retrain/start', methods=['POST'])
def start_retrain():
    global _is_retraining
    
    if _retrain_lock.acquire(blocking=False):
        try:
            if _is_retraining:
                return jsonify({'error': '模型正在重训练中'}), 400
            
            _is_retraining = True
            
            def retrain_thread():
                global _is_retraining
                try:
                    print("\n" + "="*50)
                    print("开始模型重训练...")
                    print("="*50)
                    
                    result = subprocess.run(
                        ['python', str(RETRAIN_SCRIPT_PATH)],
                        cwd=str(BASE_DIR),
                        capture_output=True,
                        text=True
                    )
                    
                    if result.returncode == 0:
                        print("模型重训练完成!")
                        print(result.stdout)
                    else:
                        print("模型重训练失败!")
                        print(result.stderr)
                except Exception as e:
                    print(f"重训练出错: {e}")
                finally:
                    _is_retraining = False
                    _retrain_lock.release()
            
            Thread(target=retrain_thread, daemon=True).start()
            
            return jsonify({
                'success': True,
                'message': '模型重训练已启动'
            })
        except:
            _is_retraining = False
            _retrain_lock.release()
            raise
    else:
        return jsonify({'error': '模型正在重训练中'}), 400


def main():
    init_database()
    
    mqtt_subscriber = MQTTSubscriber()
    mqtt_subscriber.start()
    
    print(f"\nFlask 服务器启动中...")
    print(f"访问地址: http://{SERVER_CONFIG['host']}:{SERVER_CONFIG['port']}")
    
    app.run(
        host=SERVER_CONFIG['host'],
        port=SERVER_CONFIG['port'],
        debug=False,
        use_reloader=False
    )


if __name__ == '__main__':
    main()
