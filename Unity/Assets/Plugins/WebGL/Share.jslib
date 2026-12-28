// Called by Share.cs. 1: the browser shows its share sheet; 0: the text is in the clipboard.
mergeInto(LibraryManager.library, {
  ShareText: function (pointer) {
    const text = UTF8ToString(pointer);
    // Both exist only on https and localhost.
    const copy = () => navigator.clipboard?.writeText(text).catch(error => console.warn("Not copied: " + error));
    if (!navigator.share) { copy(); return 0; }
    navigator.share({ text }).catch(error => { if (error.name !== "AbortError") copy(); }); // AbortError: the player closed the sheet
    return 1;
  }
});
