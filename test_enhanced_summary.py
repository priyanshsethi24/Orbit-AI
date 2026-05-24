#!/usr/bin/env python3
"""
Test script for enhanced AI summary functionality
Tests the improved answer quality in Orbit AI system
"""

import requests
import json
import time

# Configuration
BACKEND_URL = "http://localhost:5001"
TEST_QUESTIONS = [
    "Show me vehicles with expired insurance policies",
    "Count total active vehicles in the system", 
    "List vehicles with expired fitness certificates",
    "Find vehicles needing PUC renewal",
    "Show me insurance policies expiring in next 30 days"
]

def test_enhanced_summaries():
    """Test the enhanced AI summary functionality"""
    print("Testing Enhanced AI Summary Quality")
    print("=" * 50)
    
    session_id = f"test_session_{int(time.time())}"
    
    for i, question in enumerate(TEST_QUESTIONS, 1):
        print(f"\nTest {i}: {question}")
        print("-" * 40)
        
        try:
            # Send request to backend
            response = requests.post(
                f"{BACKEND_URL}/api/aiquery/query",
                json={
                    "question": question,
                    "sessionId": session_id
                },
                headers={"Content-Type": "application/json"},
                timeout=30
            )
            
            if response.status_code == 200:
                data = response.json()
                
                # Display enhanced summary
                print(f"Status: Success")
                print(f"AI Overview: {data.get('aiOverview', 'No overview available')}")
                print(f"Records Found: {len(data.get('tableData', []))}")
                
                # Show follow-up questions
                follow_ups = data.get('followUpQuestions', [])
                if follow_ups:
                    print(f"Smart Follow-ups:")
                    for j, follow_up in enumerate(follow_ups[:3], 1):
                        print(f"   {j}. {follow_up}")
                
                # Show SQL query if available
                if data.get('sqlQuery'):
                    print(f"Generated SQL: {data['sqlQuery'][:100]}...")
                    
            else:
                print(f"Error: HTTP {response.status_code}")
                print(f"Response: {response.text}")
                
        except requests.exceptions.RequestException as e:
            print(f"Connection Error: {e}")
        except Exception as e:
            print(f"Unexpected Error: {e}")
        
        # Small delay between requests
        time.sleep(1)
    
    print("\n" + "=" * 50)
    print("Enhanced Summary Testing Complete!")

def test_backend_connectivity():
    """Test if backend is running and accessible"""
    print("Testing Backend Connectivity...")
    
    try:
        response = requests.get(f"{BACKEND_URL}/api/aiquery/examples", timeout=10)
        if response.status_code == 200:
            print("Backend is running and accessible")
            return True
        else:
            print(f"Backend returned HTTP {response.status_code}")
            return False
    except requests.exceptions.RequestException as e:
        print(f"Cannot connect to backend: {e}")
        print(f"Make sure the backend is running on {BACKEND_URL}")
        return False

if __name__ == "__main__":
    print("Orbit AI Enhanced Summary Test Suite")
    print("Testing improved answer quality and insights")
    print()
    
    # Test connectivity first
    if test_backend_connectivity():
        print()
        test_enhanced_summaries()
    else:
        print("\nTo start the backend:")
        print("   cd backend/OrbitAI.Backend")
        print("   dotnet run")