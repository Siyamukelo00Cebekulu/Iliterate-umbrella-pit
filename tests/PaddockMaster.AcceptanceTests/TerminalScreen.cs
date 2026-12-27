using System.Text;

namespace PaddockMaster.AcceptanceTests;

/// <summary>
/// What the terminal shows: a grid of characters built from the program's
/// output. It knows the control sequences a full-screen program uses and
/// ignores the rest. Not thread-safe; <see cref="GamePlayer"/> locks around it.
/// </summary>
internal sealed class TerminalScreen
{
    private readonly char[,] _text;
    private readonly bool[,] _lit;
    private readonly Action<string> _reply;
    private readonly StringBuilder _sequence = new();
    private State _state;
    private int _row;
    private int _column;
    private (int Row, int Column) _saved;
    private bool _background;
    private bool _inverse;
    private int _scrollTop;
    private int _scrollBottom;

    /// <param name="reply">Answers the program's questions, such as where the cursor is.</param>
    public TerminalScreen(int columns, int rows, Action<string> reply)
    {
        Columns = columns;
        Rows = rows;
        _reply = reply;
        _text = new char[rows, columns];
        _lit = new bool[rows, columns];
        _scrollBottom = rows - 1;
        Clear(0, 0, rows - 1, columns - 1);
    }

    private enum State
    {
        Text,
        Escape,
        Control,
        SystemCommand,
        SystemCommandEscape,
        Charset
    }

    public int Columns { get; }

    public int Rows { get; }

    public string[] Lines => Enumerable.Range(0, Rows)
        .Select(row => new string(Enumerable.Range(0, Columns).Select(column => _text[row, column]).ToArray()).TrimEnd())
        .ToArray();

    /// <summary>Whether this cell is drawn on a coloured bar, as the chosen menu item is.</summary>
    public bool IsLit(int row, int column) => _lit[row, column];

    public void Write(ReadOnlySpan<char> output)
    {
        foreach (char character in output)
        {
            Write(character);
        }
    }

    private void Write(char character)
    {
        switch (_state)
        {
            case State.Text:
                WriteText(character);
                break;
            case State.Escape:
                _state = State.Text;
                switch (character)
                {
                    case '[':
                        _sequence.Clear();
                        _state = State.Control;
                        break;
                    case ']' or 'P' or '_' or '^':
                        _state = State.SystemCommand;
                        break;
                    case '(' or ')' or '*' or '+' or '#':
                        _state = State.Charset;
                        break;
                    case '7':
                        _saved = (_row, _column);
                        break;
                    case '8':
                        (_row, _column) = _saved;
                        break;
                    case 'M':
                        ReverseLineFeed();
                        break;
                }

                break;
            case State.Control:
                if (character is >= '@' and <= '~')
                {
                    _state = State.Text;
                    Control(character, _sequence.ToString());
                }
                else
                {
                    _sequence.Append(character);
                }

                break;
            case State.SystemCommand:
                _state = character switch
                {
                    '\a' => State.Text,
                    '\u001b' => State.SystemCommandEscape,
                    _ => State.SystemCommand
                };
                break;
            case State.SystemCommandEscape or State.Charset:
                _state = State.Text;
                break;
        }
    }

    private void WriteText(char character)
    {
        switch (character)
        {
            case '\u001b':
                _state = State.Escape;
                return;
            case '\r':
                _column = 0;
                return;
            case '\n':
                LineFeed();
                return;
            case '\b':
                _column = Math.Max(0, Math.Min(_column, Columns - 1) - 1);
                return;
            case '\t':
                _column = Math.Min(Columns - 1, (_column / 8 + 1) * 8);
                return;
            case < ' ' or '\u007f':
                return;
        }

        // A full line wraps only when the next character comes.
        if (_column >= Columns)
        {
            _column = 0;
            LineFeed();
        }

        _text[_row, _column] = character;
        _lit[_row, _column] = _background || _inverse;
        _column++;
    }

    private void Control(char command, string parameters)
    {
        bool isPrivate = parameters.Length > 0 && parameters[0] is '?' or '>' or '=';
        int[] numbers = parameters.TrimStart('?', '>', '=')
            .Split(';', ':')
            .Select(part => int.TryParse(part, out int number) ? number : 0)
            .ToArray();
        int Number(int index, int fallback) => index < numbers.Length && numbers[index] > 0 ? numbers[index] : fallback;
        int count = Number(0, 1);
        int column = Math.Min(_column, Columns - 1);
        switch (command)
        {
            case 'A':
                _row = Math.Max(0, _row - count);
                _column = column;
                break;
            case 'B' or 'e':
                _row = Math.Min(Rows - 1, _row + count);
                _column = column;
                break;
            case 'C' or 'a':
                _column = Math.Min(Columns - 1, column + count);
                break;
            case 'D':
                _column = Math.Max(0, column - count);
                break;
            case 'E':
                _row = Math.Min(Rows - 1, _row + count);
                _column = 0;
                break;
            case 'F':
                _row = Math.Max(0, _row - count);
                _column = 0;
                break;
            case 'G' or '`':
                _column = Math.Min(Columns, count) - 1;
                break;
            case 'd':
                _row = Math.Min(Rows, count) - 1;
                break;
            case 'H' or 'f':
                _row = Math.Min(Rows, count) - 1;
                _column = Math.Min(Columns, Number(1, 1)) - 1;
                break;
            case 'J':
                if (numbers[0] >= 2)
                {
                    Clear(0, 0, Rows - 1, Columns - 1);
                }
                else if (numbers[0] == 1)
                {
                    Clear(0, 0, _row, column);
                }
                else
                {
                    Clear(_row, column, Rows - 1, Columns - 1);
                }

                break;
            case 'K':
                Clear(_row, numbers[0] == 0 ? column : 0, _row, numbers[0] == 1 ? column : Columns - 1);
                break;
            case 'X':
                Clear(_row, column, _row, Math.Min(Columns, column + count) - 1);
                break;
            case 'S':
                Scroll(count);
                break;
            case 'T':
                Scroll(-count);
                break;
            case 'r' when !isPrivate:
                _scrollTop = Number(0, 1) - 1;
                _scrollBottom = Math.Min(Rows, Number(1, Rows)) - 1;
                (_row, _column) = (0, 0);
                break;
            case 'h' when isPrivate && numbers.Contains(1049):
                Clear(0, 0, Rows - 1, Columns - 1);
                break;
            case 's' when !isPrivate:
                _saved = (_row, _column);
                break;
            case 'u' when !isPrivate:
                (_row, _column) = _saved;
                break;
            case 'm' when !isPrivate:
                Style(numbers);
                break;
            case 'n' when numbers[0] == 6:
                _reply($"\u001b[{_row + 1};{column + 1}R");
                break;
            case 'c' when !isPrivate:
                _reply("\u001b[?1;2c");
                break;
        }
    }

    private void Style(int[] numbers)
    {
        for (int index = 0; index < numbers.Length; index++)
        {
            switch (numbers[index])
            {
                case 0:
                    _background = _inverse = false;
                    break;
                case 7:
                    _inverse = true;
                    break;
                case 27:
                    _inverse = false;
                    break;
                case 49:
                    _background = false;
                    break;
                case 38 or 48:
                    _background |= numbers[index] == 48;
                    // Skip the colour itself: 5;n or 2;r;g;b.
                    index += index + 1 < numbers.Length && numbers[index + 1] == 2 ? 4 : 2;
                    break;
                case (>= 40 and <= 47) or (>= 100 and <= 107):
                    _background = true;
                    break;
            }
        }
    }

    private void LineFeed()
    {
        if (_row == _scrollBottom)
        {
            Scroll(1);
        }
        else
        {
            _row = Math.Min(Rows - 1, _row + 1);
        }
    }

    private void ReverseLineFeed()
    {
        if (_row == _scrollTop)
        {
            Scroll(-1);
        }
        else
        {
            _row = Math.Max(0, _row - 1);
        }
    }

    /// <summary>Moves the scroll region up by <paramref name="lines"/>, or down when negative.</summary>
    private void Scroll(int lines)
    {
        int step = Math.Sign(lines);
        for (int time = 0; time < Math.Min(Rows, Math.Abs(lines)); time++)
        {
            (int from, int to) = step > 0 ? (_scrollTop, _scrollBottom) : (_scrollBottom, _scrollTop);
            for (int row = from; row != to; row += step)
            {
                for (int column = 0; column < Columns; column++)
                {
                    _text[row, column] = _text[row + step, column];
                    _lit[row, column] = _lit[row + step, column];
                }
            }

            Clear(to, 0, to, Columns - 1);
        }
    }

    /// <summary>
    /// Blanks from one cell to another, reading order, both included. Blanked
    /// cells take the current background: Windows draws the end of a bar so.
    /// </summary>
    private void Clear(int fromRow, int fromColumn, int toRow, int toColumn)
    {
        for (int cell = fromRow * Columns + fromColumn; cell <= toRow * Columns + toColumn; cell++)
        {
            _text[cell / Columns, cell % Columns] = ' ';
            _lit[cell / Columns, cell % Columns] = _background;
        }
    }
}
