@echo off
echo Setting up Flask frontend...
python -m venv venv
call venv\Scripts\activate.bat

echo Installing Python packages...
pip install Flask==2.3.3
pip install requests==2.31.0
pip install python-dotenv==1.0.0

echo Frontend setup complete!
echo Run 'python app.py' to start the frontend server
pause