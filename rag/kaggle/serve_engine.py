"""Runs the FuXi RAG engine (uvicorn engine:app) in a Kaggle notebook and opens a public HTTPS address for it with a
Cloudflare quick tunnel. The address is printed to the log and written to rag_url.txt; put it in VITE_FUXI_RAG_URL.

It needs two private Kaggle datasets (made by serve_on_kaggle.sh): the engine code and the Chroma data. The API keys are read
from Kaggle Secrets (Add-ons > Secrets), never from a dataset. The session ends after at most 12 hours, then the address stops
working.

The Chroma data lives in a private Hugging Face dataset repo (secrets HF_TOKEN with write access, and HF_CHROMA_REPO as
"user/name"): it is downloaded at the start and uploaded again each time a build or update has finished, so nothing is lost
when the session ends. Without those two secrets the Kaggle dataset is used and nothing is written back."""

import glob
import os
import re
import shutil
import stat
import subprocess
import sys
import threading
import time
import json
import urllib.request
from pathlib import Path

WORKING = Path("/kaggle/working")
ENGINE_DIR = WORKING / "rag"
CODE_DATASET = "fuxi-rag-code"
CHROMA_DATASET = "fuxi-rag-chroma"
PORT = 8000
CLOUDFLARED_URL = "https://github.com/cloudflare/cloudflared/releases/download/2024.12.2/cloudflared-linux-amd64"
TUNNEL_ADDRESS = re.compile(r"https://[a-z0-9-]+\.trycloudflare\.com")
TUNNEL_WAIT_SECONDS = 60
HEALTH_WAIT_SECONDS = 180
HF_TOKEN_KEY = "HF_TOKEN"
HF_REPO_KEY = "HF_CHROMA_REPO"
# How often the engine is asked whether its collections changed and are ready to be saved.
SYNC_POLL_SECONDS = 60
CHROMA_DIR = ENGINE_DIR / "chroma_data"
HF_CACHE_DIR = ".cache"  # snapshot_download keeps its bookkeeping here; it is neither uploaded nor counted
# Packages Kaggle already has in a version that works with its GPU; installing the pinned ones would replace them.
KEPT_PACKAGES = ("torch", "pytest")
# Kaggle Secrets the engine reads as environment values. A missing secret is skipped; its resource then fails by itself.
SECRET_KEYS = (
    "RAG_GEMINI_API_KEY", "RAG_GEMINI_MODEL", "RAG_NOTION_TOKEN", "RAG_TMDB_TOKEN",
    "GOOGLE_CLIENT_ID", "GOOGLE_CLIENT_SECRET", "SPOTIFY_CLIENT_ID", "SPOTIFY_CLIENT_SECRET",
    "FUXI_CORS_ORIGINS", "FUXI_DB_HOST", "FUXI_DB_PORT", "FUXI_DB_NAME", "FUXI_DB_USER", "FUXI_DB_PASSWORD",
    "RAG_TEXT_MODEL", "RAG_TEXT_THRESHOLD", "RAG_IMAGE_THRESHOLD",
    HF_TOKEN_KEY, HF_REPO_KEY,
)


def find_dataset(slug: str) -> Path:
    """Kaggle mounts a dataset at /kaggle/input/<slug>, or deeper in newer notebooks."""
    candidates = [Path(path) for path in glob.glob(f"/kaggle/input/**/{slug}", recursive=True) if Path(path).is_dir()]
    if not candidates:
        raise SystemExit(f"Dataset {slug} is not attached to this notebook.")
    return candidates[0]


def copy_tree(source: Path, target: Path) -> None:
    if target.exists():
        shutil.rmtree(target)
    shutil.copytree(source, target)


def install_requirements() -> None:
    lines = (ENGINE_DIR / "requirements.in").read_text(encoding="utf-8").splitlines()
    packages = [
        line.strip() for line in lines
        if line.strip() and not line.startswith("#") and line.split("==")[0].strip() not in KEPT_PACKAGES
    ]
    subprocess.run([sys.executable, "-m", "pip", "install", "-q", *packages], check=True)


def read_secrets() -> None:
    from kaggle_secrets import UserSecretsClient

    client = UserSecretsClient()
    for key in SECRET_KEYS:
        try:
            os.environ[key] = client.get_secret(key)
        except Exception:  # not set in this notebook
            print(f"Secret {key} is not set; skipped.")


def start_engine() -> subprocess.Popen:
    # No root .env on Kaggle: settings come from the environment above. The device is picked automatically (the Kaggle GPU).
    return subprocess.Popen(
        [sys.executable, "-m", "uvicorn", "engine:app", "--host", "127.0.0.1", "--port", str(PORT)],
        cwd=ENGINE_DIR,
    )


def wait_for_engine(engine: subprocess.Popen) -> None:
    deadline = time.time() + HEALTH_WAIT_SECONDS
    while time.time() < deadline:
        if engine.poll() is not None:
            raise SystemExit("The engine stopped while starting; see the log above.")
        try:
            urllib.request.urlopen(f"http://127.0.0.1:{PORT}/docs", timeout=3)
            return
        except Exception:
            time.sleep(2)
    raise SystemExit("The engine did not answer in time.")


def start_tunnel() -> tuple[subprocess.Popen, str]:
    binary = WORKING / "cloudflared"
    urllib.request.urlretrieve(CLOUDFLARED_URL, binary)
    binary.chmod(binary.stat().st_mode | stat.S_IEXEC)
    tunnel = subprocess.Popen(
        [str(binary), "tunnel", "--no-autoupdate", "--url", f"http://127.0.0.1:{PORT}"],
        stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True,
    )
    deadline = time.time() + TUNNEL_WAIT_SECONDS
    while time.time() < deadline:
        line = tunnel.stdout.readline()
        match = TUNNEL_ADDRESS.search(line)
        if match:
            return tunnel, match.group(0)
    raise SystemExit("No tunnel address came in time.")


def hugging_face_repo() -> tuple[str, str] | None:
    """(token, repo id) when both secrets are set; the Chroma data is then kept in that Hugging Face dataset repo."""
    token, repo = os.environ.get(HF_TOKEN_KEY), os.environ.get(HF_REPO_KEY)
    return (token, repo) if token and repo else None


def chroma_signature() -> tuple[int, int]:
    """(newest change time, total size) of the Chroma folder; it differs after any write."""
    files = [path for path in CHROMA_DIR.rglob("*") if path.is_file() and HF_CACHE_DIR not in path.parts]
    return (max((int(path.stat().st_mtime) for path in files), default=0), sum(path.stat().st_size for path in files))


def load_chroma(hub: tuple[str, str] | None) -> bool:
    """Loads the collections from the Hugging Face repo; True when that worked. Without a repo (no secret, or not made yet)
    the Kaggle dataset is used and False is returned, so the collections are uploaded once the engine runs."""
    if hub is not None:
        from huggingface_hub import snapshot_download
        from huggingface_hub.errors import RepositoryNotFoundError

        try:
            if CHROMA_DIR.exists():
                shutil.rmtree(CHROMA_DIR)
            snapshot_download(repo_id=hub[1], repo_type="dataset", token=hub[0], local_dir=CHROMA_DIR)
            print(f"Chroma data loaded from Hugging Face {hub[1]}.")
            return True
        except RepositoryNotFoundError:
            print(f"Hugging Face repo {hub[1]} does not exist yet; the Kaggle dataset is used and will be uploaded.")
    copy_tree(find_dataset(CHROMA_DATASET), CHROMA_DIR)
    return False


def engine_is_ready() -> bool:
    """True while the collections are complete and no build or update runs. Init_RAG only reports that state then."""
    try:
        request = urllib.request.Request(f"http://127.0.0.1:{PORT}/Init_RAG", method="POST")
        return json.load(urllib.request.urlopen(request, timeout=10)).get("status") == "ready"
    except Exception:
        return False


class ChromaSaver:
    """Uploads the Chroma folder to the private Hugging Face dataset repo whenever it differs from the last upload."""

    def __init__(self, hub: tuple[str, str], saved: tuple[int, int] | None) -> None:
        self._token, self._repo = hub
        self._saved = saved
        self._lock = threading.Lock()

    def save_if_changed(self) -> None:
        from huggingface_hub import HfApi

        with self._lock:
            current = chroma_signature()
            if current == self._saved:
                return
            api = HfApi(token=self._token)
            api.create_repo(self._repo, repo_type="dataset", private=True, exist_ok=True)
            api.upload_folder(
                repo_id=self._repo, repo_type="dataset", folder_path=CHROMA_DIR,
                ignore_patterns=[f"{HF_CACHE_DIR}/**"], commit_message="Chroma data of the RAG engine",
            )
            self._saved = current
            print(f"Chroma data saved to Hugging Face {self._repo}.", flush=True)

    def keep_saved(self) -> None:
        """Polls; saves only while the engine is ready, so a build in progress is never uploaded half written."""
        while True:
            time.sleep(SYNC_POLL_SECONDS)
            try:
                if engine_is_ready():
                    self.save_if_changed()
            except Exception as error:  # a failed save is tried again at the next poll
                print(f"Saving the Chroma data failed: {type(error).__name__}: {error}", flush=True)


def main() -> None:
    copy_tree(find_dataset(CODE_DATASET), ENGINE_DIR)
    install_requirements()
    read_secrets()
    hub = hugging_face_repo()
    loaded_from_hub = load_chroma(hub)
    saver = ChromaSaver(hub, chroma_signature() if loaded_from_hub else None) if hub is not None else None
    engine = start_engine()
    wait_for_engine(engine)
    if saver is not None:
        threading.Thread(target=saver.keep_saved, daemon=True).start()
    tunnel, address = start_tunnel()
    (WORKING / "rag_url.txt").write_text(address, encoding="utf-8")
    print("=" * 70)
    print(f"RAG engine address: {address}")
    print("Set VITE_FUXI_RAG_URL to it, add its page origin to FUXI_CORS_ORIGINS in the secrets, and restart the frontend.")
    print("=" * 70, flush=True)
    try:
        engine.wait()  # the notebook lives as long as the engine does
    finally:
        tunnel.terminate()
        if saver is not None:  # the engine has stopped, so nothing writes any more
            saver.save_if_changed()


if __name__ == "__main__":
    main()
