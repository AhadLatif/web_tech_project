# WEB Tech Project — Collaborative Document Editor

An online collaborative rich-text document editor built with **ASP.NET Core 10**, **PostgreSQL 18**, **React 19**, **Vite 8**, **Tailwind CSS v4**, **shadcn/ui**, **Tiptap v3**, **Yjs (CRDT)**, and **SignalR**.

## Team Members

| Role | Name | Roll Number | Feature Ownership |
| :--- | :--- | :--- | :--- |
| Member 1 | **Rafia Mehmood** | _BITF24A016_ | Identity & User Management *(swappable with Member 2)* |
| Member 2 | **Ehtisham Adeel** | _BITF24A041_ | Document Management *(swappable with Member 1)* |
| Member 3 | **Muhammad Ahmed** | _BITF24A018_ | Rich-Text Editor & Real-Time Collaboration *(paired with Member 4)* |
| Member 4 | **Ahad Latif** | _BITF24A007_ | Sharing, Permissions, Security & Collab Integration *(paired with Member 3)* |

## Quick Start (Local Development)

### Prerequisites
- **.NET 10 SDK** (`10.0.x`)
- **Node.js 24 LTS** (`npm`)
- **Docker** (PostgreSQL 18 + Mailpit)

### 1. Start Local Database & Email Inbox
```bash
docker compose up -d
```
- PostgreSQL 18 runs on `localhost:5432`
- Mailpit Web Inbox (for email verification links) runs on `http://localhost:8025`

### 2. Restore Local Tools, Apply Migrations & Run Backend
```bash
dotnet tool restore
cd apps/api
dotnet ef database update
dotnet run
```
Optional — configure Google OAuth locally using .NET User Secrets (never commit secrets):
```bash
dotnet user-secrets set "GoogleAuth:ClientId" "<your-client-id>"
dotnet user-secrets set "GoogleAuth:ClientSecret" "<your-client-secret>"
```

### 3. Install Dependencies & Run Frontend
```bash
cd apps/web
npm ci
npm run dev
```
Open `http://localhost:5173`. Vite proxies `/api` and `/hubs` to the ASP.NET Core backend automatically.

### 4. Local Verification Commands
```bash
# Backend
dotnet format apps/api/Api.csproj --verify-no-changes
dotnet build
dotnet test

# Frontend
cd apps/web
npm run typecheck && npm run lint && npm run test && npm run build
```

## Project Documentation
- [AI Agent Governance](AGENTS.md)
- [Technology Stack](docs/tech-stack.md)
- [System Architecture & Data Flows](docs/architecture.md)
- [Database Design & Migrations](docs/database.md)
- [API & SignalR Contracts](docs/api-contract.md)
- [Authentication & Security](docs/security.md)
- [Team Ownership & Dependencies](docs/team-ownership.md)
- [Design System](docs/design-system.md)
- [Coding Standards](docs/coding-standards.md)
- [Git Workflow & CI](docs/development-workflow.md)
- [Testing & Deployment](docs/testing-and-deployment.md)
- [Roadmap & Backlog](docs/roadmap.md)
- [AI Decision Logs](docs/ai-decision-logs/TEMPLATE.md)
- [Viva Preparation Guide](docs/viva-prep.md)

