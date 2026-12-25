"""Backward-compatible entrypoint for the real persistent FAISS service."""
try:
    from .xrai_vector_service import create_app
except ImportError:
    from xrai_vector_service import create_app

app = create_app("faiss")
