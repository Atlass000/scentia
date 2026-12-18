using Scentia.Contracts;

namespace Scentia.Catalog.Application;

public sealed class NoteVocabularyContract : INoteVocabulary
{
    public bool IsNote(string id) => NoteVocabulary.Default.Contains(id);

    public bool IsFamily(string id) => NoteVocabulary.Default.Families.Any(f => f.Id == id);
}
