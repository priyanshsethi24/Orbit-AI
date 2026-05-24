from flask import Flask, render_template, request, jsonify
import requests
import os
from datetime import datetime
from dotenv import load_dotenv

load_dotenv()

app = Flask(__name__)
app.secret_key = os.getenv('SECRET_KEY', 'orbit-ai-secret-key')

BACKEND_URL = os.getenv('BACKEND_URL', 'http://localhost:5001')

@app.route('/')
def index():
    return render_template('enhanced_chat.html')

@app.route('/chat', methods=['POST'])
def chat():
    try:
        data = request.json
        question = data.get('question')
        session_id = data.get('sessionId')
        
        response = requests.post(f'{BACKEND_URL}/api/aiquery/query', 
                               json={'question': question, 'sessionId': session_id},
                               timeout=30)
        
        if response.status_code == 200:
            return jsonify(response.json())
        else:
            return jsonify({'answer': 'Sorry, I encountered an error processing your question.'})
            
    except Exception as e:
        return jsonify({'answer': f'Error: {str(e)}'})

if __name__ == '__main__':
    app.run(debug=True, port=3000, host='0.0.0.0')