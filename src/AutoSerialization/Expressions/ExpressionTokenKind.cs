namespace AutoSerialization;

/// <summary>
/// Categorizes tokens produced by <see cref="ExpressionLexer"/>.
/// </summary>
public enum ExpressionTokenKind
{
    EndOfInput = 0,

    // Literals
    StringLiteral,
    IntegerLiteral,
    LongLiteral,
    DoubleLiteral,
    BooleanLiteral,
    NullLiteral,

    // Identifiers
    Identifier,

    // Punctuation & reference prefixes
    Dot,
    DoubleColon,
    OpenParen,
    CloseParen,
    Dollar,
    At,

    // Arithmetic operators
    Plus,
    Minus,
    Star,
    Slash,
    Percent,

    // Comparison & equality operators
    EqualEqual,
    BangEqual,
    Less,
    LessEqual,
    Greater,
    GreaterEqual,

    // Logical operators
    AmpersandAmpersand,
    PipePipe,
    Bang
}

