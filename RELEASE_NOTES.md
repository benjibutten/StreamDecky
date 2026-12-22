# What's changed

<!-- Update this list together with user-visible changes under src/. -->

- **StreamDecky runs on .NET 11.** It is still included in the download, so there
  is nothing extra to install. Very old processors without SSE4.2 can no longer
  run StreamDecky.
- **A smaller grid no longer deletes buttons.** Buttons that do not fit are
  hidden, and return when you enlarge the grid.
- **The buttons in the overlay stay on the screen.** They stop at the edge when you
  drag them, and buttons that had ended up outside it are moved back.
- **Switch Layout buttons keep their target** when you add or rename pages and
  virtual layouts.
- **StreamDecky stops instead of typing into the wrong window.** If the program
  you were using loses focus before or while text is typed, the rest is not sent
  and a notification tells you so. Opening the overlay only pauses the text until
  you close it.
- **Simulated typing** presses Enter once per line break, and types letters such
  as å, ä and ö as real key presses in games.
- **A gamepad combination that contains A, LB, RB or the D-pad** no longer also
  presses that button in the overlay.
- **Safer data.** A damaged profile import can no longer keep StreamDecky from
  starting, and files that another program has locked are not replaced. A red bar
  in the main window tells you when your changes cannot be saved.
- **Record the current hotkey again.** Pressing it while recording no longer opens
  the overlay.
- **Safer updates and logs.** The downloaded installer cannot be swapped while
  Windows asks for approval, and Ask no longer writes your question to the log.
