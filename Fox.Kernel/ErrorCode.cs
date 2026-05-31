namespace Fox;

// Minimal port of fox::ErrorCode.
public readonly struct ErrorCode
{
    public readonly int Code;
    public bool IsSuccess => Code >= 0;
    public bool IsFailure => Code < 0;

    public ErrorCode(int code) => Code = code;

    public static ErrorCode Success => new ErrorCode(0);
    public static ErrorCode Failure => new ErrorCode(-1);
}