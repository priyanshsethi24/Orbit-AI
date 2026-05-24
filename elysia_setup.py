from elysia import Elysia, Tool
import psycopg2
import pandas as pd
from openai import OpenAI

class SQLTool(Tool):
    def __init__(self, db_config):
        self.conn = psycopg2.connect(**db_config)
    
    def execute(self, sql: str):
        df = pd.read_sql(sql, self.conn)
        return df

class NLtoSQLTool(Tool):
    def __init__(self, openai_key):
        self.client = OpenAI(api_key=openai_key)
    
    def run(self, question: str):
        response = self.client.chat.completions.create(
            model="gpt-4",
            messages=[{"role": "user", "content": f"Convert to SQL: {question}"}]
        )
        return response.choices[0].message.content

# Setup Elysia workflow
elysia = Elysia()
elysia.add_tool("nl_to_sql", NLtoSQLTool("your-openai-key"))
elysia.add_tool("sql_executor", SQLTool({"host": "localhost", "database": "your_db"}))

# Start Elysia UI
elysia.start()