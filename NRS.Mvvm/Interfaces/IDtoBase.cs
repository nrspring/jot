namespace NRS.Mvvm.Interfaces;

public interface IDtoBase
{
    bool HasChanges { get; set; }
    bool HasErrors { get; set; }
}
