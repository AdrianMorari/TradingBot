#!/usr/bin/env python3
"""Consistent SQLite snapshots and offline restores; no raw copy of live WAL files."""
import argparse
from contextlib import closing
from datetime import datetime, timezone
import os
from pathlib import Path
import sqlite3
import uuid


def check(connection):
    if connection.execute("PRAGMA integrity_check").fetchall() != [("ok",)]:
        raise ValueError("SQLite integrity check failed")
    tables = {row[0] for row in connection.execute("SELECT name FROM sqlite_master WHERE type='table'")}
    if not {"PaperAccounts", "PaperTrades", "AppSettings"}.issubset(tables):
        raise ValueError("Not a TradingBot database")


def readonly(path):
    return sqlite3.connect(Path(path).resolve().as_uri() + "?mode=ro", uri=True, timeout=30)


def backup(database, directory):
    database, directory = Path(database), Path(directory)
    if not database.is_file():
        raise ValueError("Database does not exist")
    directory.mkdir(parents=True, exist_ok=True)
    stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%SZ")
    destination = directory / f"tradingbot-{stamp}-{uuid.uuid4().hex[:8]}.sqlite"
    try:
        with closing(readonly(database)) as source, closing(sqlite3.connect(destination)) as target:
            source.backup(target)
            check(target)
        os.chmod(destination, 0o600)
        return destination
    except Exception:
        destination.unlink(missing_ok=True)
        raise


def restore(snapshot, database, directory):
    snapshot, database = Path(snapshot), Path(database)
    if snapshot.resolve() == database.resolve():
        raise ValueError("Snapshot and live database must differ")
    # Validate before touching the destination. The caller must stop all writers.
    with closing(readonly(snapshot)) as source:
        check(source)
        if database.exists():
            backup(database, directory)
        database.parent.mkdir(parents=True, exist_ok=True)
        with closing(sqlite3.connect(database, timeout=30)) as target:
            source.backup(target)
            check(target)
    if os.geteuid() == 0 and os.environ.get("APP_DATA_UID"):
        uid = int(os.environ["APP_DATA_UID"])
        os.chown(database, uid, uid)
    return database


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=["backup", "restore"])
    parser.add_argument("snapshot", nargs="?")
    parser.add_argument("--database", default="/data/tradingbot.db")
    parser.add_argument("--directory", default="/backups")
    args = parser.parse_args()
    os.umask(0o077)
    if args.action == "restore" and not args.snapshot:
        parser.error("restore requires a snapshot path")
    try:
        result = backup(args.database, args.directory) if args.action == "backup" else restore(args.snapshot, args.database, args.directory)
        print(result)
    except (OSError, ValueError, sqlite3.Error):
        parser.exit(1, "Database maintenance failed. Check paths, permissions, free space and database integrity.\n")


if __name__ == "__main__":
    main()
