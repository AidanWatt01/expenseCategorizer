# Architecture

```mermaid
flowchart LR
    UI[Expense.App Blazor UI] --> API[Expense.Api]
    SW[Swagger Client] --> API
    API --> DATA[Expense.Data / EF Core]
    DATA --> DB[(SQLite)]
    API --> ML[Expense.ML / ML.NET]
    ML --> MODELS[(models/*.zip)]
    API --> MODELS
```

## Project boundaries

- `Expense.App`: user-facing screens for import, labeling, training, prediction, and insights.
- `Expense.Api`: endpoint orchestration, request validation, workflow actions.
- `Expense.Data`: entities, `ExpenseDbContext`, migrations, SQLite access.
- `Expense.ML`: model train/evaluate/predict logic and confidence outputs.
- `Expense.Tests`: ML and CSV parser tests.
