# Mono.Cecil 0.11.5

The netstandard 2.0 build of [Mono.Cecil](https://github.com/jbevain/cecil).
`build.rs` checks both files and embeds them in the runtime adapter, which reads and
rewrites the game program on the player's computer. They are never written to disk there.

| File | SHA-256 |
|---|---|
| `Mono.Cecil.dll` | `2EF35493FD1B75B3704F7068FC7DD26623FC9DDD93C6CD578D9F8A11DE4F12A5` |
| `Mono.Cecil.Rocks.dll` | `0487BAF527521AF48333E485A38940E8C36C3A37573FE5D36CBA7140FE2C75DC` |

Both came from the test platform extension of Visual Studio 18 (`Common7/IDE/Extensions/TestPlatform/Extensions`).
`LICENSE` is the Mono.Cecil section of `ThirdPartyNotices.txt` in the `TestPlatform` folder there, copied word for word.
