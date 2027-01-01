# Contributing

Bug reports, test results, fixes and new features are all welcome. English or Korean is fine.

## Issues

- **Bugs:** say what you did, what happened and what you expected. Add your Unity version, graphics card, phone model and Android version, and the text of any error.
- **Larger changes:** open an issue or comment on an existing one before you start, so that nobody does the same work twice. Small fixes can go straight to a pull request.
- Look for the [`help wanted`](https://github.com/jinhyeonseo01/Unity-Mobile-Remote/labels/help%20wanted) label if you want something to work on.

## Pull requests

1. Fork the repository and make a branch from `main`.
2. Make your change. Keep one topic per pull request and follow the style of the code around it.
3. Test it (see below).
4. Open the pull request. Say what it changes and why, and how you tested it.

The [development guide](Docs/Development.md) explains the setup, the builds and the project's rules. The ones that matter most:

- Add nothing to game builds, and leave the user's project as it was.
- A change of the protocol goes into the package, the app and [Protocol.md](Docs/Protocol.md) together.
- Write code, comments and documents in English. New text in the app needs all four languages.
- Do not raise the version or add an APK. That happens with a release.
- Never commit keys, passwords or other secrets.

## Testing

**Finish testing before you open the pull request.** Work that is still untested belongs in a draft or an issue.

- Run the editor tests in **Window > General > Test Runner > EditMode**. All of them have to pass.
- If you changed the app, run `Companion/Android/build.ps1`, which also runs its tests.
- If you changed the encoder, run `Native/Encoder/build.ps1`, which tests it on D3D12 and D3D11.
- If the change affects video, sound, input or the connection, try it on a real phone with the [checks in the guide](Docs/Development.md#tests).
- Add a test for a fixed bug or new behavior where you can.

In the pull request, name the Unity version, graphics card and phone you used. If you could not test something, say so.

## Using AI

AI tools are allowed. You are responsible for the result:

- Read and understand every change before you submit it, and be ready to answer questions about it.
- Test it completely, as described above. "The AI said it works" is not a test.
- Report only results that you really measured or saw.

Pull requests that were clearly not tested may be closed without a full review.

## License

By contributing, you agree that your contribution is licensed under the project's [Apache License 2.0](LICENSE). Submit only work that you have the right to share, and name the source and license of anything you took from elsewhere.
