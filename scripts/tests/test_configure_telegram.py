import contextlib
import importlib.util
import io
from pathlib import Path
import stat
import tempfile
import unittest
from unittest.mock import patch

spec = importlib.util.spec_from_file_location('configure_telegram', Path(__file__).parents[1] / 'configure-telegram.py')
setup = importlib.util.module_from_spec(spec)
spec.loader.exec_module(setup)


class TelegramSetupTests(unittest.TestCase):
    def test_discovers_channel_post_and_admin_membership_destinations(self):
        result = setup.destinations({'result': [
            {'channel_post': {'chat': {'id': -100111, 'type': 'channel', 'title': 'BTC alerts'}}},
            {'my_chat_member': {'chat': {'id': -100222, 'type': 'channel', 'title': 'Other channel'}}},
        ]})
        self.assertEqual({'-100111': 'channel: BTC alerts', '-100222': 'channel: Other channel'}, result)

    def test_preserves_private_setup_but_ignores_unrelated_groups(self):
        result = setup.destinations({'result': [
            {'message': {'chat': {'id': 123, 'type': 'private', 'first_name': 'Owner'}}},
            {'message': {'chat': {'id': -55, 'type': 'group', 'title': 'Group'}}},
            {},
        ]})
        self.assertEqual({'123': 'private: Owner'}, result)

    def test_saves_channel_configuration_with_private_permissions_and_no_token_output(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / 'scripts').mkdir()
            output = io.StringIO()
            with patch.object(setup, '__file__', str(root / 'scripts' / 'configure-telegram.py')), \
                    patch.object(setup.getpass, 'getpass', return_value='123456:fake-test-secret'), \
                    patch('builtins.input', side_effect=['n', '-1001234567890']), contextlib.redirect_stdout(output):
                setup.main()
            target = root / '.env.telegram'
            self.assertEqual(stat.S_IMODE(target.stat().st_mode), 0o600)
            self.assertIn('Telegram__ChatId=-1001234567890', target.read_text())
            self.assertIn('Telegram__Enabled=true', target.read_text())
            self.assertNotIn('fake-test-secret', output.getvalue())


if __name__ == '__main__':
    unittest.main()
