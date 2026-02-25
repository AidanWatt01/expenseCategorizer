# Expense Categorizer

Portfolio-grade expense categorization API with a human-in-the-loop labeling workflow, ML.NET training pipeline, model versioning, and analytics endpoints.

## What it does

- Import transactions from CSV with automatic header/column detection.
- Review/filter transactions and apply labels (single and bulk).
- Train a multiclass model from labeled rows using holdout evaluation.
- Auto-categorize unlabeled transactions with confidence scores.
- Track label corrections in an audit trail (`LabelEvents`).
- Store model versions with metrics and activate/deactivate versions.
- Expose prediction + metrics + insights APIs for dashboards or UI clients.

## Solution layout

- `Expense.Api`: ASP.NET Core minimal API + Swagger.
- `Expense.Data`: EF Core + SQLite + migrations.
- `Expense.ML`: ML.NET train/evaluate/predict service.
- `Expense.App`: Blazor UI with 5 screens (Import, Transactions, Training, Playground, Insights).
- `Expense.Tests`: ML and CSV parsing tests.

See [architecture.md](docs/architecture.md) and [api-contract.md](docs/api-contract.md).

## Demo flow

1. `POST /api/import/preview` to inspect CSV headers/rows.
2. `POST /api/import/csv` to import transactions.
3. `GET /api/transactions?filter=unlabeled` and apply labels.
4. `POST /api/model/train` to train and register a version.
5. `POST /api/transactions/predict-missing` to classify unlabeled rows.
6. Correct mistakes via `POST /api/transactions/{id}/label`.
7. Retrain and compare versions via `GET /api/model/versions`.

## Data model

### `Transactions`

- `Id`
- `Date`
- `Description`
- `Amount`
- `Category` (ground truth/final label, nullable)
- `PredictedCategory`
- `PredictionScore`
- `CreatedAt`

### `ModelVersions`

- `Id`
- `Version` (for example `2026-02-25_173015`)
- `TrainedAt`
- `TrainingRowCount`
- `CategoryCount`
- `MicroAccuracy`
- `MacroAccuracy`
- `LogLoss`
- `ModelFilePath`
- `IsActive`

### `LabelEvents`

- `Id`
- `TransactionId`
- `OldCategory`
- `NewCategory`
- `ChangedBy`
- `ChangedAt`

## ML pipeline

- Input features: `Description` (text), `Amount` (numeric).
- Text featurization: `FeaturizeText`.
- Trainer: `SdcaMaximumEntropy` multiclass classifier.
- Evaluation: train/test split (80/20), `MicroAccuracy`, `MacroAccuracy`, `LogLoss`, confusion matrix.
- Output: predicted category + confidence + top 3 probabilities.

## Quick start

1. Restore/build:

```bash
dotnet restore
dotnet build ExpenseCategorizer.slnx
```

2. Run API:

```bash
dotnet run --project Expense.Api
```

3. Run UI (new terminal):

```bash
dotnet run --project Expense.App
```

4. Open:

- API docs: `https://localhost:7213/swagger` (or `http://localhost:5189/swagger`)
- Blazor UI: `https://localhost:7006` (or `http://localhost:5167`)

5. Import sample CSV:

- [sample-transactions.csv](samples/sample-transactions.csv)

## Test

```bash
dotnet test ExpenseCategorizer.slnx
```

## Screenshots/GIFs

Add portfolio screenshots under [screenshots/](screenshots/).

Recommended captures:

- CSV import preview and one-click import
- transaction labeling table + filters
- model training response with metrics/confusion matrix
- single prediction (`/api/predict`) with top 3 probabilities
- insights endpoints visualized in charts

## Notes

- SQLite DB file defaults to `expense.db` (or `expense.dev.db` in Development).
- Model artifacts are saved in `Expense.Api/models/`.
- API is intentionally front-end agnostic so you can pair it with Blazor or React.
