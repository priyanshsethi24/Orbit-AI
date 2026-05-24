# Orbit AI Frontend (Flask)

## Quick Start

### 1. Setup Python Environment
```bash
python -m venv venv
venv\Scripts\activate  # Windows
pip install -r requirements.txt
```

### 2. Create requirements.txt
```
Flask==2.3.3
requests==2.31.0
flask-socketio==5.3.6
python-dotenv==1.0.0
```

### 3. Basic Flask App Structure

#### app.py
```python
from flask import Flask, render_template, request, jsonify
import requests
import os

app = Flask(__name__)
app.secret_key = os.getenv('SECRET_KEY', 'your-secret-key')

# Backend API URL
BACKEND_URL = os.getenv('BACKEND_URL', 'http://localhost:5000')

@app.route('/')
def index():
    return render_template('chat.html')

@app.route('/chat', methods=['POST'])
def chat():
    question = request.json.get('question')
    
    # Send to .NET backend
    response = requests.post(f'{BACKEND_URL}/api/ai/chat', 
                           json={'question': question})
    
    return jsonify(response.json())

if __name__ == '__main__':
    app.run(debug=True, port=3000)
```

### 4. Chat Interface Template

#### templates/chat.html
```html
<!DOCTYPE html>
<html>
<head>
    <title>Orbit AI - Chartered ERP Assistant</title>
    <link href="https://cdn.jsdelivr.net/npm/bootstrap@5.1.3/dist/css/bootstrap.min.css" rel="stylesheet">
</head>
<body>
    <div class="container mt-4">
        <h1>Orbit AI Assistant</h1>
        
        <div id="chat-container" class="border rounded p-3 mb-3" style="height: 400px; overflow-y: auto;">
            <!-- Chat messages will appear here -->
        </div>
        
        <div class="input-group">
            <input type="text" id="question-input" class="form-control" 
                   placeholder="Ask anything about your ERP data...">
            <button class="btn btn-primary" onclick="sendQuestion()">Send</button>
        </div>
    </div>

    <script>
        function sendQuestion() {
            const question = document.getElementById('question-input').value;
            if (!question) return;
            
            // Add user message to chat
            addMessage('user', question);
            
            // Send to backend
            fetch('/chat', {
                method: 'POST',
                headers: {'Content-Type': 'application/json'},
                body: JSON.stringify({question: question})
            })
            .then(response => response.json())
            .then(data => {
                addMessage('ai', data.answer);
            });
            
            document.getElementById('question-input').value = '';
        }
        
        function addMessage(sender, message) {
            const container = document.getElementById('chat-container');
            const messageDiv = document.createElement('div');
            messageDiv.className = sender === 'user' ? 'text-end mb-2' : 'text-start mb-2';
            messageDiv.innerHTML = `
                <div class="badge ${sender === 'user' ? 'bg-primary' : 'bg-secondary'} p-2">
                    ${message}
                </div>
            `;
            container.appendChild(messageDiv);
            container.scrollTop = container.scrollHeight;
        }
    </script>
</body>
</html>
```

### 5. Run the Application
```bash
python app.py
```

### 6. Sample Questions to Test
- "How many vehicles are registered today?"
- "Show me expired documents"
- "What's the revenue this month?"
- "Which users are most active?"