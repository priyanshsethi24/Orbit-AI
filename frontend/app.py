from flask import Flask, render_template, request, jsonify, send_file
import requests
import os
from datetime import datetime
from dotenv import load_dotenv
from gtts import gTTS
import tempfile, os

load_dotenv()

app = Flask(__name__)
app.secret_key = os.getenv('SECRET_KEY', 'orbit-ai-secret-key')

# Backend API URL
BACKEND_URL = os.getenv('BACKEND_URL', 'http://localhost:5001')

@app.route('/')
def index():
    return render_template('chat.html')

@app.route('/chat', methods=['POST'])
def chat():
    try:
        data = request.json
        action = data.get('action')
        
        # Handle CSV export
        if action == 'export-csv':
            sql_query = data.get('sqlQuery')
            print(f"Exporting CSV for query: {sql_query}")
            
            response = requests.post(f'{BACKEND_URL}/api/aiquery/export-csv', 
                                   json={'sqlQuery': sql_query},
                                   timeout=30)
            
            print(f"Backend response status: {response.status_code}")
            
            if response.status_code == 200:
                from flask import Response
                return Response(
                    response.content,
                    mimetype='text/csv',
                    headers={'Content-Disposition': f'attachment; filename="orbit_ai_export_{datetime.now().strftime("%Y%m%d_%H%M%S")}.csv"'}
                )
            else:
                print(f"Backend error: {response.text}")
                return jsonify({'error': 'Export failed'}), 400
        
        # Handle regular chat
        question = data.get('question')
        session_id = data.get('sessionId')
        language = data.get('language', 'en')
        
        # Send to .NET backend
        response = requests.post(f'{BACKEND_URL}/api/aiquery/query', 
                               json={'question': question, 'sessionId': session_id, 'language': language},
                               timeout=30)
        print(response.json())
        if response.status_code == 200:
            return jsonify(response.json())
        else:
            return jsonify({'answer': 'Sorry, I encountered an error processing your question.'})
        
            
    except requests.exceptions.RequestException:
        return jsonify({'answer': 'Backend service is not available. Please try again later.'})
    except Exception as e:
        return jsonify({'answer': f'Error: {str(e)}'})

@app.route("/tts", methods=["POST"])
def tts():
    data = request.get_json(force=True)
    text = data.get("text", "").strip()
    lang = data.get("lang", "en").lower()
    print("This API is working now")
    if not text:
        return jsonify({"error": "No text provided"}), 400

    try:
        tts = gTTS(text=text, lang=lang, slow = False)
        tmpfile = tempfile.NamedTemporaryFile(delete=False, suffix=".mp3")
        tts.save(tmpfile.name)
        return send_file(tmpfile.name, mimetype="audio/mpeg")
    except Exception as e:
        print("❌ TTS Error:", e)
        return jsonify({"error": str(e)}), 500


@app.route('/favicon.ico')
def favicon():
    return app.send_static_file('favicon.ico')

@app.route('/health')
def health():
    return jsonify({'status': 'healthy'})

if __name__ == '__main__':
    app.run(debug=True, port=3000, host='0.0.0.0', use_reloader=True, reloader_type='stat')