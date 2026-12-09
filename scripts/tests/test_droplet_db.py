import importlib.util
from pathlib import Path
import sqlite3
import tempfile
import unittest

spec = importlib.util.spec_from_file_location("droplet_db", Path(__file__).resolve().parents[1] / "droplet-db.py")
dbtool = importlib.util.module_from_spec(spec)
spec.loader.exec_module(dbtool)


class BackupTests(unittest.TestCase):
    def test_live_wal_snapshot_and_restore(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            live = root / "live.db"
            with sqlite3.connect(live) as writer:
                writer.execute("PRAGMA journal_mode=WAL")
                for table in ["PaperAccounts", "PaperTrades", "AppSettings"]:
                    writer.execute(f"CREATE TABLE {table} (value TEXT)")
                writer.execute("INSERT INTO PaperAccounts VALUES ('before')")
                writer.commit()
                snapshot = dbtool.backup(live, root / "backups")
                writer.execute("UPDATE PaperAccounts SET value='after'")
                writer.commit()
            dbtool.restore(snapshot, live, root / "backups")
            with sqlite3.connect(live) as restored:
                self.assertEqual(restored.execute("SELECT value FROM PaperAccounts").fetchone()[0], "before")
            self.assertEqual(len(list((root / "backups").glob("*.sqlite"))), 2)

    def test_invalid_snapshot_does_not_replace_database(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            live = root / "live.db"
            with sqlite3.connect(live) as connection:
                connection.execute("CREATE TABLE preserved (value TEXT)")
                connection.execute("INSERT INTO preserved VALUES ('keep')")
            invalid = root / "invalid.sqlite"
            invalid.write_bytes(b"not a database")
            with self.assertRaises(sqlite3.DatabaseError):
                dbtool.restore(invalid, live, root / "backups")
            with sqlite3.connect(live) as connection:
                self.assertEqual(connection.execute("SELECT value FROM preserved").fetchone()[0], "keep")


if __name__ == "__main__":
    unittest.main()
