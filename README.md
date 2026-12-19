\# AutoMAUI



\*\*AI-assisted workflow automation platform built with .NET MAUI and ASP.NET Core.\*\*



AutoMAUI enables users to create, manage, and execute automation workflows through a conversational interface powered by Large Language Models (LLMs).



Instead of manually defining every automation step, users can describe what they want to accomplish in natural language. The AI translates their requests into structured workflow proposals that can be reviewed, validated, and approved before execution.



\## What AutoMAUI Delivers



\- \*\*Conversational Automation:\*\* Describe automation tasks using natural language.

\- \*\*AI-Powered Workflow Generation:\*\* Transform user requests into structured workflow proposals using GGUF-compatible language models.

\- \*\*Workflow Management:\*\* Create, edit, validate, and manage workflow definitions.

\- \*\*Workflow Execution:\*\* Execute approved workflows through Elsa Workflows.

\- \*\*Execution Monitoring:\*\* Inspect execution status, results, and history.

\- \*\*Cross-Platform Experience:\*\* Access the platform through native .NET MAUI and Web clients.



\## Architecture



AutoMAUI consists of a shared client experience and an ASP.NET Core backend.



\### Client

\- \*\*.NET MAUI:\*\* Native application.

\- \*\*Blazor:\*\* Shared Razor UI and Web application.

\- \*\*MudBlazor:\*\* UI component library.



\### Server

\- \*\*ASP.NET Core:\*\* REST API and application host.

\- \*\*Elsa Workflows:\*\* Workflow execution engine.

\- \*\*GGUF Inference:\*\* Local or remotely hosted language models for workflow generation.

\- \*\*Persistence:\*\* Storage for workflow definitions, revisions, and execution data.



AI-generated workflows are treated as untrusted proposals. They must pass validation and receive explicit user approval before execution.



\## Technology Stack



\- .NET 11

\- C#

\- .NET MAUI

\- Blazor

\- MudBlazor

\- ASP.NET Core

\- Elsa Workflows

\- GGUF

\- llama.cpp / LLamaSharp



\## Repository Structure



```text

AutoMAUI/

├── src/

│   ├── client/

│   │   ├── AutoMAUI.Client/

│   │   ├── AutoMAUI.Client.Shared/

│   │   ├── AutoMAUI.Client.Web/

│   │   ├── AGENTS.md

│   │   └── ROADMAP.md

│   │

│   └── server/

│       ├── AutoMAUI.Server/

│       ├── AutoMAUI.Server.Application/

│       ├── AutoMAUI.Server.Composition/

│       ├── AutoMAUI.Server.Domain/

│       ├── AutoMAUI.Server.Infrastructure/

│       ├── AGENTS.md

│       └── ROADMAP.md

│

├── AGENTS.md

└── AutoMAUI.slnx

```



\## Development



Requirements:



\- .NET 11 SDK (`11.0.100`)

\- Git

\- An IDE or editor with .NET support



Build the solution:



```bash

dotnet restore AutoMAUI.slnx

dotnet build AutoMAUI.slnx

```



Run the server and the desired client host using their respective project configurations.



\## Project Status



AutoMAUI is under active development.



The initial development roadmap prioritizes the backend foundation, workflow persistence, Elsa integration, inference infrastructure, and API capabilities before completing the client experience.



See the following documents for implementation stages and development guidelines:



\- `src/server/ROADMAP.md`

\- `src/client/ROADMAP.md`

\- `AGENTS.md`



\## License



AutoMAUI is licensed under the \[Mozilla Public License 2.0 (MPL-2.0)](https://www.mozilla.org/en-US/MPL/2.0/).



See the \[`LICENSE.md`](./LICENSE.md) file for the complete license text.

