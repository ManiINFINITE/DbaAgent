# DBA Agent: Autonomous Relational Database Architect

![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-16-4169E1?logo=postgresql&logoColor=white)
![Docker](https://img.shields.io/badge/Docker-required%20for%20validation-2496ED?logo=docker&logoColor=white)
![Spectre.Console](https://img.shields.io/badge/UI-Spectre.Console-blueviolet)

A state-driven command-line agent written in C# (.NET 10) that turns a plain-language problem brief into a complete relational database design. It interviews you about the requirements, compares DBMS engines, writes the design documentation (with Mermaid ER diagrams), propagates your revisions across every artifact, generates dialect-specific `schema.sql` and `seed.sql`, and finally **runs both scripts on a real PostgreSQL instance**, asking the LLM to repair any error it hits.

Built as an individual project for the **Database Laboratory** course at **Shiraz University** (Fall 2026).

- **Instructor:** Dr. Farnush Manavi
- **Grader:** Ali Bagherieh

---

## Table of Contents

- [How It Works](#how-it-works)
- [Key Features](#key-features)
- [Tech Stack](#tech-stack)
- [Repository Structure](#repository-structure)
- [Getting Started](#getting-started)
- [Usage](#usage)
- [Generated Artifacts](#generated-artifacts)
- [Live Validation (Bonus)](#live-validation-bonus)
- [LLM Usage and Cost](#llm-usage-and-cost)
- [Known Limitations](#known-limitations)
- [Documentation](#documentation)
- [License and Academic Integrity](#license-and-academic-integrity)

---

## How It Works

The agent is a deterministic **finite state machine**. Instead of one giant prompt, the design process moves through six durable stages, followed by an optional validation step. The state is saved to disk after every stage, so a session can be interrupted and resumed.

```text
 ┌─────────────┐     ┌──────────────┐     ┌────────────────┐
 │   Stage 1   │ ──> │   Stage 2    │ ──> │    Stage 3     │
 │   Intake    │     │  Interview   │     │ DBMS Selection │
 └─────────────┘     └──────────────┘     └────────────────┘
  Actors, entities,   7 question           Compares 4 DBMSs,
  processes           categories, 2-4      defaults to
                      rounds               PostgreSQL
                                                  │
                                                  ▼
 ┌─────────────┐     ┌──────────────┐     ┌────────────────┐
 │   Stage 6   │ <── │   Stage 5    │ <── │    Stage 4     │
 │ SQL + Seed  │     │ Revision Loop│     │  Design Docs   │
 └─────────────┘     └──────────────┘     └────────────────┘
  schema.sql          Impact analysis,     conceptual-model.md
  seed.sql            multi-file update,   logical-schema.md
        │             changelog.md         normalization.md
        ▼                                  assumptions.md
 ┌────────────────────────────────────────┐
 │  Bonus: validation on real PostgreSQL  │
 │  Docker + Npgsql, self-healing repair  │
 └────────────────────────────────────────┘
```

| Stage | What happens |
|---|---|
| **1. Intake** | Extracts actors, entities and processes from your description. |
| **2. Interview** | Asks 4 to 6 questions per round across 7 categories. At least 2 and at most 4 rounds; an LLM evaluator returns JSON (`status`, `reasoning`) to decide when the requirements are sufficient. Produces `requirements.md`. |
| **3. DBMS selection** | Scores PostgreSQL, SQL Server, MySQL and SQLite against the requirements and records the choice with a `[SELECTED_DBMS: X]` tag. Produces `dbms-choice.md`. |
| **4. Design docs** | Generates the conceptual model, logical schema, normalization analysis and assumptions, one after another, so each builds on the previous one. |
| **5. Revision loop** | You describe a change. An impact-analysis prompt returns JSON listing the affected files, each one is regenerated, and the change is logged in `changelog.md`. A revision can also switch the DBMS. |
| **6. SQL generation** | Writes `schema.sql` for the chosen DBMS, then `seed.sql` generated from the finished DDL. |
| **Bonus** | Executes both scripts on a PostgreSQL container and repairs failures automatically. |

---

## Key Features

- **Prompts live outside the code.** There are no prompt strings in C#. All 15 prompts plus a shared Mermaid rules fragment are external [Scriban](https://github.com/scriban/scriban) templates in `DbaAgent.Cli/prompts/`.
- **Durable sessions.** State is stored in `output/<project>/state.json`. The start menu lets you resume any earlier project.
- **Multiple projects.** Each scenario gets its own workspace folder, so you can design a clinic, a gym and a library side by side.
- **Provider-agnostic LLM client.** Any OpenAI-compatible endpoint works (Gemini, OpenAI, GapGPT, Azure OpenAI, local Ollama). Only `appsettings.json` changes. Calls are retried up to `MaxAttempts` times, with `Retry-After` handling for HTTP 429.
- **Atomic revision propagation.** One requested change updates every affected design file and appends an entry to `changelog.md`.
- **Deterministic output cleanup (`TextSanitizer`).** Strips outer markdown code fences, removes `<think>` blocks, and repairs common Mermaid ER syntax mistakes (quoted relationship labels, normalized attribute lines, closed entity blocks) so diagrams render.
- **Full audit log.** Every LLM call (stage, attempt, prompts, response, duration, success flag, error) is appended to `logs/llm_calls.jsonl`.
- **Self-healing validation.** `schema.sql` and `seed.sql` are run on real PostgreSQL. On failure, the exact engine error (code, line, detail) is sent back to the LLM for a fix, up to a configurable number of attempts.

---

## Tech Stack

| Area | Technology |
|---|---|
| Language / runtime | C#, .NET 10 |
| LLM access | [OpenAI .NET SDK](https://www.nuget.org/packages/OpenAI) 2.14.0 (against any OpenAI-compatible endpoint) |
| Prompt templating | [Scriban](https://www.nuget.org/packages/Scriban) 7.5.3 |
| Database access | [Npgsql](https://www.nuget.org/packages/Npgsql) 10.0.3 |
| Terminal UI | [Spectre.Console](https://spectreconsole.net/) |
| Configuration | `Microsoft.Extensions.Configuration` (JSON + environment variables) |
| Persistence | `System.Text.Json` (`state.json`) |
| Test database | Docker, `postgres:16-alpine` |

Default provider in the reference setup: **Google Gemini** through its OpenAI-compatible endpoint (temperature 0.2).

---

## Repository Structure

```text
.
├── DbaAgent.sln
├── DbaAgent.Cli/                    # Entry point and terminal UI
│   ├── Program.cs
│   ├── appsettings.example.json     # Copy to appsettings.json and add your key
│   └── prompts/                     # Scriban templates
│       ├── mermaid_rules.scriban
│       ├── stage1_intake_system.scriban
│       ├── stage1_intake_user.scriban
│       ├── stage2_interview_questions.scriban
│       ├── stage2_interview_evaluate.scriban
│       ├── stage2_synthesize_requirements.scriban
│       ├── stage3_dbms_selection.scriban
│       ├── stage4_conceptual.scriban
│       ├── stage4_logical.scriban
│       ├── stage4_normalization.scriban
│       ├── stage4_assumptions.scriban
│       ├── stage5_impact_analysis.scriban
│       ├── stage5_update_file.scriban
│       ├── stage6_schema.scriban
│       ├── stage6_seed.scriban
│       └── stage6_sql_repair.scriban
├── DbaAgent.Core/                   # Workflow engine
│   ├── Models/                      # SessionState, WorkflowStage, LlmConfig, DbValidationConfig, LlmCallLog
│   ├── Services/                    # LlmService, PromptService, StateManager, TextSanitizer,
│   │                                # PostgresValidator, LlmCallLogger (+ interfaces)
│   ├── Stages/                      # Stage1Intake ... Stage6SqlGeneration, ValidationEngine
│   └── Validation/                  # DatabaseProvisioner (Docker + per-project DB), DocumentValidator
├── Documents/                       # Architecture Report and Critique Report (PDF)
├── output/                          # Generated per-project deliverables (git-ignored)
├── logs/                            # llm_calls.jsonl audit log (git-ignored)
└── README.md
```

---

## Getting Started

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Docker](https://www.docker.com/products/docker-desktop/) (only needed for the live validation step)
- An API key for an OpenAI-compatible provider

### 1. Clone

```bash
git clone https://github.com/<your-username>/DbaAgent.git
cd DbaAgent
```

### 2. Configure

`appsettings.json` is git-ignored because it contains your API key. Create it from the example:

```bash
cp DbaAgent.Cli/appsettings.example.json DbaAgent.Cli/appsettings.json
```

Then edit `DbaAgent.Cli/appsettings.json`:

```json
{
  "LlmConfig": {
    "Provider": "Gemini",
    "BaseUrl": "https://generativelanguage.googleapis.com/v1beta/openai/",
    "ApiKey": "YOUR_API_KEY_HERE",
    "ModelName": "gemini-2.5-flash",
    "Temperature": 0.2,
    "MaxAttempts": 3
  },
  "DbValidationConfig": {
    "PostgresConnectionString": "Host=localhost;Port=5433;Database=postgres;Username=postgres;Password=postgres;",
    "MaxRepairAttempts": 3
  }
}
```

`DbValidationConfig` is optional; the defaults apply when it is omitted. Keep the connection-string port in sync with the Docker port (5433).

**Switching providers** only needs `BaseUrl`, `ApiKey` and `ModelName`:

| Provider | `BaseUrl` |
|---|---|
| OpenAI | `https://api.openai.com/v1` |
| Gemini | `https://generativelanguage.googleapis.com/v1beta/openai/` |
| GapGPT | `https://api.gapgpt.app/v1` |
| Ollama (local) | `http://localhost:11434/v1` (use `"ollama"` as the key) |

You can also keep the key out of the file with an environment variable:

```bash
export LlmConfig__ApiKey="your-key"      # PowerShell: $env:LlmConfig__ApiKey="your-key"
```

> **Never commit `appsettings.json`.** If a key was ever shared or committed, rotate it.

### 3. Run

```bash
dotnet build
dotnet run --project DbaAgent.Cli
```

You do **not** need to start PostgreSQL manually. When you accept the validation step, the agent starts (or creates) a Docker container named `pg-test` on port `5433` by itself. To start it yourself:

```bash
docker run --name pg-test -e POSTGRES_PASSWORD=postgres -p 5433:5432 -d postgres:16-alpine
```

---

## Usage

1. Choose **Create new project** (or **Resume project**) and give it a name, for example `clinic`.
2. Paste your system description. Finish multi-line input by typing `END` on its own line.
3. Answer the interview questions. The agent decides when it has enough information.
4. Review the generated design. Use **Request a design modification** as many times as you like; every change is propagated and logged.
5. Choose **Approve design and proceed to SQL Generation**.
6. Accept the validation prompt to test the scripts on real PostgreSQL.

A shortened session looks like this:

```text
── Stage 1: System Intake ──
Describe the system you need a database for:
(When finished, type END on a new line and press Enter)
...
END
✔ Analyzing requirements and extracting domain entities...

── Stage 2: Requirements Interview ──
── Interview Round 1 ──  (6 questions)
── Interview Round 2 ──  (follow-ups)
Evaluation: sufficient information gathered.

── Stage 3: DBMS Selection ──
Selected DBMS: PostgreSQL

── Stage 4: Design Documentation ──
✔ conceptual-model.md  ✔ logical-schema.md  ✔ normalization.md  ✔ assumptions.md

── Stage 5: Revision Loop ──
> Request a design modification
Revision applied; propagated to the affected files; entry added to changelog.md
> Approve design and proceed to SQL Generation

── Stage 6: SQL Generation ──
✔ schema.sql  ✔ seed.sql

── Bonus: Real DBMS Validation Loop ──
SUCCESS: schema.sql and seed.sql executed cleanly on PostgreSQL.
```

---

## Generated Artifacts

Each project gets its own folder, `output/<project>/`:

| File | Stage | Contents |
|---|---|---|
| `state.json` | all | Serialized session state (used for resume) |
| `requirements.md` | 2 | Formal requirements specification |
| `dbms-choice.md` | 3 | DBMS comparison and justification |
| `conceptual-model.md` | 4 | Entities, relationships, Mermaid ER diagram |
| `logical-schema.md` | 4 | Tables, types, keys, indexes, diagram |
| `normalization.md` | 4 | Functional dependencies, normal-form analysis, deliberate denormalizations |
| `assumptions.md` | 4 | Boundaries, soft-delete rules, ambiguities |
| `changelog.md` | 5 | Audit trail of every revision |
| `schema.sql` | 6 | Executable DDL for the chosen DBMS |
| `seed.sql` | 6 | Realistic sample data in foreign-key order |

---

## Live Validation (Bonus)

The validation engine closes the loop between generated SQL and a real database:

1. `DatabaseProvisioner` makes sure the Docker container is running on port 5433 and creates one database per project (`dba_agent_<project>`).
2. `PostgresValidator` runs `schema.sql`, then `seed.sql`, through Npgsql.
3. On an error, the PostgreSQL error code, message, line and detail are passed to `stage6_sql_repair.scriban`, the LLM returns corrected script(s), and the run is retried.
4. This repeats up to `MaxRepairAttempts` (default 3). Every attempt appears in `logs/llm_calls.jsonl` as `ValidationLoop_Failure`, `ValidationLoop_Repair` or `ValidationLoop_Success`.

Typical errors the loop has fixed in practice: tables created in the wrong dependency order (`42P01`), seed values that do not match an enum (`22P02`), duplicate type creation after a partial run (`42710`), and unique-constraint collisions in seed data (`23505`).

Only PostgreSQL has a validator at the moment.

---

## LLM Usage and Cost

The code logs prompts and responses but not provider-reported token counts, so the figures below are **estimates** (about 4 characters per token) from the audit log of seven complete projects:

| Metric | Value |
|---|---|
| LLM calls | about 157 (152 successful) |
| Input tokens | about 500,000 |
| Output tokens | about 184,000 |
| Total | about 680,000 |
| Average per project | about 22 calls, 95,000 to 100,000 tokens |
| Total model response time | about 45 minutes |

Stages 4 and 6 are the most expensive, since each passes the previous documents back into the prompt. Using a flash/mini-class model keeps a full project very cheap.

---

## Known Limitations

- Live validation supports **PostgreSQL only**. If another DBMS is selected, SQL is still generated but validation is not available.
- Token usage is estimated from text length, not read from the provider's usage metadata.
- LLM output is non-deterministic; complex schemas may need all repair attempts, and a failed validation can still require a manual fix.
- Mermaid repair is regex-based and covers the common failure patterns, not every possible one.

---

## Documentation

The `Documents/` folder contains the two reports required by the course:

1. **DBA Agent Architecture Report:** the state machine, Scriban prompt layer, session persistence, validation loop and limitations.
2. **DBA Agent Critique Report:** the LLM failures met during development and the architectural fixes for each.

---

## License and Academic Integrity

This project was submitted as an individual assignment for the Database Laboratory course at Shiraz University. The code, prompt architecture and documentation were designed and implemented by the author. External libraries and tools are credited in accordance with course policy.
