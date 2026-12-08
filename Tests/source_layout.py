"""Read the actual component sources for legacy offline structural tests.

The old assertions check business logic, not whether a call is qualified with
its component name. Normalize only those prefixes and indentation. New class
boundary checks use the raw component files instead.
"""
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[1]
COMPONENTS = ('FuelSwitchConfigurator', 'EditorUi', 'ConfigEmitter',
              'SnapshotSerializer', 'PresetManager', 'VolumeMath')
SOURCES = {name: (ROOT / 'Source' / (name + '.cs')).read_text()
           for name in COMPONENTS}

# Match strings/chars/comments before matching identifiers and punctuation.
TOKEN = re.compile(r'//[^\n]*|/\*[\s\S]*?\*/|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])*\'|[A-Za-z_][A-Za-z_0-9]*|\s+|.', re.S)
PREFIX = {'editor', 'Ui', 'Emitter', 'Volume', 'Presets', 'ConfigEmitter',
          'PresetManager', 'SnapshotSerializer', 'library'}


def normalize(text, nested=False):
    if nested:
        text = '\n'.join(line[4:] if line.startswith('    ') else line
                         for line in text.split('\n'))
    tokens = TOKEN.findall(text)
    output = []
    i = 0
    while i < len(tokens):
        if tokens[i] in PREFIX and i + 1 < len(tokens) and tokens[i + 1] == '.':
            i += 2
            continue
        output.append(tokens[i])
        i += 1
    return ''.join(output)


NORMALIZED = {name: normalize(text, name != 'FuelSwitchConfigurator')
              for name, text in SOURCES.items()}
S = '\n'.join(NORMALIZED.values())


def section(start, end=None):
    """Return the named method body, independent of its previous file neighbor.

    The optional legacy end marker is no longer used because the following
    method may have moved to another component. Braces in comments and
    string/character literals are not treated as method delimiters.
    """
    for name, text in NORMALIZED.items():
        # Restrict the search to declarations, not method calls/comments.
        match = re.search(r'^        (?:public |private |internal |protected )?' + re.escape(start), text, re.M)
        if match is None:
            continue
        offset = match.start() + text[match.start():].index(start)
        depth = 0
        opened = False
        for token in TOKEN.finditer(text, offset):
            if token.group() == '{':
                depth += 1
                opened = True
            elif token.group() == '}':
                depth -= 1
                if opened and depth == 0:
                    return text[offset:token.end()]
        raise AssertionError(f'Unbalanced method {start} in {name}')
    raise AssertionError(f'No method declaration matching {start}')
