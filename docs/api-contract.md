# API Contract

## Import

- `POST /api/import/preview`
  - `multipart/form-data`: `file`
  - auto-detects header/column mapping and returns first 20 rows
- `POST /api/import/csv`
  - `multipart/form-data`: `file`
  - auto-detects Date/Description/Amount columns
  - imports valid rows into SQLite

## Transactions

- `GET /api/transactions?filter=unlabeled&minScore=0.55&category=Groceries&search=uber&page=1&pageSize=100`
- `POST /api/transactions/{id}/label`
- `POST /api/transactions/bulk/label`
- `POST /api/transactions/bulk/confirm`
- `POST /api/transactions/predict-missing`

## Model lifecycle

- `POST /api/model/train`
- `GET /api/model/versions`
- `POST /api/model/versions/{id}/activate`
- `POST /api/predict`

## Metrics + insights

- `GET /api/metrics/model`
- `GET /api/insights/monthly-spend-by-category`
- `GET /api/insights/top-merchants?top=10`
- `GET /api/insights/unusual-spend`
- `GET /api/insights/model-quality`
