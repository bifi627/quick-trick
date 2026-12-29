// Called by GoogleLogin.cs. Google hands out the token only through a button that it draws itself, so that one opens over the game.
mergeInto(LibraryManager.library, {
  AskGoogle__deps: ["$stringToNewUTF8", "free"],
  AskGoogle: function (clientIdPointer, languagePointer, done) {
    const client_id = UTF8ToString(clientIdPointer), locale = UTF8ToString(languagePointer);
    const dialog = document.createElement("dialog");
    let token = "", closedByPlayer = 1;
    dialog.style.cssText = "border: 0; border-radius: 12px; padding: 8px 24px 32px; background: #fff; color-scheme: light";
    dialog.innerHTML = '<form method="dialog" style="text-align: right; margin-right: -16px"><button aria-label="Close" style="width: 44px; height: 44px; border: 0; background: none; color: #0b1c3a; font-size: 24px">&times;</button></form><div style="display: flex; justify-content: center; min-width: 200px; min-height: 44px"></div>';
    dialog.onkeydown = event => { event.stopPropagation(); if (event.key === "Enter") dialog.close(); }; // Unity listens to the whole page and swallows Tab, and Enter on the X
    dialog.onclose = () => { // by the button, the back key or the code below
      dialog.remove();
      const answer = stringToNewUTF8(token);
      {{{ makeDynCall("vpi", "done") }}}(answer, closedByPlayer);
      _free(answer);
    };
    const show = () => {
      google.accounts.id.initialize({ client_id, callback: answer => { token = answer.credential; dialog.close(); } });
      google.accounts.id.renderButton(dialog.lastChild, { size: "large", locale });
    };
    document.body.append(dialog);
    dialog.showModal();
    if (window.google?.accounts) { show(); return; }
    const script = document.createElement("script"); // not in the page: whoever does not log in with Google asks Google for nothing
    script.src = "https://accounts.google.com/gsi/client";
    script.onload = show;
    script.onerror = () => { script.remove(); closedByPlayer = 0; dialog.close(); };
    document.head.append(script);
  }
});
