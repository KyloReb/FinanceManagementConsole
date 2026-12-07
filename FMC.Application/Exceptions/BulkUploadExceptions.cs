namespace FMC.Application.Exceptions;

/// <summary>The workbook is encrypted and needs the file password before it can be parsed.</summary>
public sealed class WorkbookPasswordRequiredException : Exception
{
    public WorkbookPasswordRequiredException(string message) : base(message) { }
    public WorkbookPasswordRequiredException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>The supplied workbook password did not unlock the file.</summary>
public sealed class InvalidWorkbookPasswordException : Exception
{
    public InvalidWorkbookPasswordException(string message) : base(message) { }
    public InvalidWorkbookPasswordException(string message, Exception inner) : base(message, inner) { }
}
