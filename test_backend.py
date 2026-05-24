import requests
import json

# Test the backend API
backend_url = "http://localhost:5001"

def test_backend():
    try:
        # Test the query endpoint
        response = requests.post(
            f"{backend_url}/api/aiquery/query",
            json={"question": "Show me all fitness certificates"},
            timeout=30
        )
        
        print(f"Status Code: {response.status_code}")
        print(f"Response: {response.text}")
        
        if response.status_code == 200:
            print("✅ Backend is working!")
        else:
            print("❌ Backend returned an error")
            
    except requests.exceptions.ConnectionError:
        print("❌ Cannot connect to backend. Make sure it's running on port 5001")
    except Exception as e:
        print(f"❌ Error: {e}")

if __name__ == "__main__":
    test_backend()