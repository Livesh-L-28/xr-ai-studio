"""Subprocess persistence & Windows clean-delete verification for ChromaDB."""
import shutil
import subprocess
import sys
import tempfile

UPSERT_CODE = """
import sys, chromadb
c = chromadb.PersistentClient(path=sys.argv[1])
col = c.get_or_create_collection("persist_test")
col.upsert(ids=["d1"], documents=["Valve V-102 closed"], embeddings=[[1.0, 0.0, 0.0]])
print(f"SUB1_COUNT={col.count()}")
"""

QUERY_CODE = """
import sys, chromadb
c = chromadb.PersistentClient(path=sys.argv[1])
col = c.get_collection("persist_test")
res = col.query(query_embeddings=[[0.9, 0.1, 0.0]], n_results=1, include=["documents"])
print(f"SUB2_DOC={res['documents'][0][0]}")
"""

def main():
    root = tempfile.mkdtemp(prefix="xrai_chroma_subproc_")
    try:
        r1 = subprocess.run([sys.executable, "-c", UPSERT_CODE, root], capture_output=True, text=True, check=True)
        print(r1.stdout.strip())
        r2 = subprocess.run([sys.executable, "-c", QUERY_CODE, root], capture_output=True, text=True, check=True)
        print(r2.stdout.strip())
        assert "SUB1_COUNT=1" in r1.stdout
        assert "SUB2_DOC=Valve V-102 closed" in r2.stdout
    finally:
        shutil.rmtree(root)
        print("CLEAN_DELETE_OK=True")

if __name__ == "__main__":
    main()
