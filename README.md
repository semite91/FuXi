# FuXi

<img src="fuxi.jpeg" alt="FuXi logo" width="120" />

FuXi is a personal, single-user flashcard app that helps one learner build English vocabulary. It sends timed push notifications that open a flashcard carousel, and fills the back of each card with personalised content (stories, pictures, quotes, music and movie references) retrieved with RAG from the learner's own sources.

**Repository:** <https://github.com/semite91/FuXi>

## Features

- **Flashcard carousel** – the front asks whether you know the word; the back shows the translation, personalised Word Content and your Word History.
- **Rotation** – a limited set of words is presented, with configurable Rotation Count, Rotation Period and Reinforcement Period; hard words can be flagged for extra review.
- **Push notifications** – a PWA using the Web Push API; notifications are sent only inside Notification Windows chosen on the schedule calendar.
- **RAG-generated content** – Notion, Google Drive, Letterboxd/TMDB and Spotify are indexed into embeddings, then used to build content for each word.
- **Offline-friendly PWA** – service worker, web manifest and bundled fonts (Baloo 2, Nunito).
- Single learner, no authentication.

Domain terms (Learner, Word, Rotation, Due, Notification Window, …) are defined in [GLOSSARY.md](GLOSSARY.md). The full project specification is in [project.md](project.md).

## Repository layout

| Folder | Description |
| --- | --- |
| `wwwroot/` | React + TypeScript PWA (Vite, LESS, React Router) |
| `backend/` | .NET API with EF Core (PostgreSQL) and Quartz.NET; tests in `fuxi_api_tests` |
| `rag/` | Python FastAPI RAG engine (embeddings, ChromaDB, Gemini) and its tests |
| `prompts/` | LLM prompt templates used by the RAG engine |
| `infrastructure/` | Setup scripts and test scenarios/results |
| `standards/` | Project standards (e.g. third-party library policy) |

## Pages

`/words` (default), `/flashcard`, `/active`, `/schedule`, `/config`, `/settings`.

## Prerequisites

- .NET SDK 10
- PostgreSQL 16
- Node.js (for the PWA)
- Python 3.13 (CPU-only PyTorch is enough)

On Ubuntu, `infrastructure/setup/setup_environment.sh` (run as root) installs the .NET SDK and PostgreSQL, creates local env files and the database role. It is safe to run more than once.

## Configuration

Secrets live in a git-ignored `.env` file at the repository root. Copy the template and fill in the values:

```bash
cp .env.example .env
```

It covers the PostgreSQL connection, CORS origins, Notion / Google Drive / Spotify OAuth credentials, VAPID keys for web push, frontend API URLs (`VITE_*`) and `RAG_*` settings. Never commit `.env`.

## Running

Docker is not used; every part runs directly on the machine.

```bash
# API (listens on http://localhost:5000)
cd backend/fuxi_api && dotnet run
```

```bash
# PWA (http://localhost:5173)
cd wwwroot && npm install && npm run dev
```

```bash
# RAG engine (http://localhost:8000)
cd rag && pip install -r requirements.txt && uvicorn engine:app --port 8000
```

## Tests

```bash
cd backend && dotnet test
```

```bash
cd wwwroot && npm test
```

```bash
cd rag && pytest
```

`RAG_LIVE_TESTS=true` enables the tests that load real models and call real APIs. `infrastructure/test/recreate_test_database.sh` recreates the test database.

## Development

FuXi is an AI-first project developed with the Claude Code agent harness; `project.md` is the initializer instruction for it.
