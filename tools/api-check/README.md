# API checks

Two scripts that back the claims about the OJS 3.5 API in the README and the wiki. Both read the OpenAPI document of
OJS 3.5.0-7:

```bash
curl -o swagger-source.json https://raw.githubusercontent.com/pkp/ojs/3_5_0-7/docs/dev/swagger-source.json
```

## Coverage

```bash
dotnet run --project tools/api-check/coverage -- swagger-source.json
```

Calls every public method of the library against a fake server and matches the requests with the operations in the
document. It needs no OJS server, and it fails if an operation is missing that has no path segment starting with `_`.

Result for OJS 3.5.0-7: **143 of 150** operations; the other 7 all have such a segment.

This shows that the library has a method for each operation. It does not show that each one was tried on a live server;
the live tests do that for part of them.

## How OJS writes values in JSON

```bash
export OJS_BASE_URL=http://127.0.0.1:8099 OJS_JOURNAL=lab OJS_USE_INDEX_PHP=1 OJS_TOKEN=...
python3 tools/api-check/sample_json.py swagger-source.json --id submissionId=1,2 --id publicationId=1,2 --start 2026-12-01 --end 2026-12-21
```

Sends a GET request to each GET path and reports how numbers, dates and Booleans are written. The report has field names
and formats, not values, so it contains no personal data.

Result on 2026-12-23: 95 requests, 72 JSON responses.

* `id`, `stageId` and `status` were always numbers.
* Digits in quotes appeared in text fields (`number` of an issue, `doiPrefix`) and in the `value` of usage timelines.
* Dates came as `YYYY-MM-DD HH:MM:SS`, `YYYY-MM-DD` and, in announcements, ISO 8601.

The server was a new installation of OJS 3.5.0-7 on PHP 8.3 and MariaDB 10.11, with one journal, one published article,
one submission in review, one issue, one announcement and generated usage statistics. Part of that data was written
straight to the database. The counts depend on the data, and another database may give other types.
