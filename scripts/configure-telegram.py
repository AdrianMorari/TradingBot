#!/usr/bin/env python3
"""Configure outgoing notifications locally, without placing tokens in chat or shell history."""
import getpass
import json
import os
from pathlib import Path
import re
import shlex
import sys
import urllib.parse
import urllib.request


def destinations(data):
    chats = {}
    for update in data.get('result', []):
        event = update.get('channel_post') or update.get('message') or update.get('my_chat_member') or {}
        chat = event.get('chat', {})
        if chat.get('type') in ('private', 'channel') and 'id' in chat:
            label = chat.get('title') or chat.get('username') or chat.get('first_name', 'Private chat')
            chats[str(chat['id'])] = f"{chat['type']}: {label}"
    return chats


def main():
    print('Create a bot with @BotFather (/newbot).')
    print('For your channel: add the bot as an administrator with Post Messages permission, then publish a channel post.')
    print('For a private chat instead: open your bot and send /start once.')
    token = getpass.getpass('Bot token (hidden): ').strip()
    if not re.fullmatch(r'[0-9]+:[A-Za-z0-9_-]+', token):
        raise ValueError('Invalid bot token format.')
    # One-time setup discovery only. The running application never reads Telegram messages.
    if input('Look up channel/private chat IDs from recent setup events? [y/N]: ').strip().lower() == 'y':
        try:
            query = urllib.parse.urlencode({'timeout': 0, 'allowed_updates': json.dumps(['message', 'channel_post', 'my_chat_member'])})
            with urllib.request.urlopen('https://api.telegram.org/bot' + token + '/getUpdates?' + query, timeout=15) as response:
                data = json.load(response)
            if not data.get('ok'):
                raise ValueError('Lookup failed.')
            chats = destinations(data)
            for chat_id, name in chats.items():
                print(f'  {chat_id}: {name}')
            if not chats:
                print('No destinations found. Publish a new channel post after adding the bot, or send /start in private, then run setup again.')
        except Exception:
            # urllib errors can include the token-bearing URL; never print their raw content.
            print('Could not look up chat IDs. Check the token/connectivity, or enter a known chat ID.')
    chat_id = input('Destination channel/chat ID (channels usually start with -100): ').strip()
    if not re.fullmatch(r'-?[0-9]+', chat_id):
        raise ValueError('Enter a numeric Telegram chat ID.')
    target = Path(__file__).resolve().parent.parent / '.env.telegram'
    values = {'Telegram__Enabled': 'true', 'Telegram__BotToken': token, 'Telegram__ChatId': chat_id}
    text = '# Local Telegram secrets. Do not commit or share this file.\n'
    text += ''.join('export ' + key + '=' + shlex.quote(value) + '\n' for key, value in values.items())
    flags = os.O_WRONLY | os.O_CREAT | os.O_TRUNC | getattr(os, 'O_NOFOLLOW', 0)
    with os.fdopen(os.open(target, flags, 0o600), 'w') as config:
        os.fchmod(config.fileno(), 0o600)
        config.write(text)
    print('Saved private configuration to .env.telegram. Token was not displayed.')
    print('Restart ./scripts/dev.sh to enable BTCUSDT 15m signal-change alerts.')
    print('No message is sent on first activation; monitoring begins with the next signal change.')


if __name__ == '__main__':
    try:
        main()
    except (KeyboardInterrupt, EOFError):
        print('\nSetup cancelled.', file=sys.stderr)
        sys.exit(1)
    except (OSError, ValueError):
        print('Setup failed. Check the entered values and file permissions.', file=sys.stderr)
        sys.exit(1)
