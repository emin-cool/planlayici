# Contributing

Bug reports and pull requests are welcome in English or Turkish. / Hata bildirimi ve katkı Türkçe ya da İngilizce olabilir.

- **Bugs:** say what you did, what you expected and what happened, plus your system and app version. Remove personal events from screenshots; `--demo` opens a sample week.
- **Code:** keep changes small, add a test for behaviour that can break, and run `dotnet test` before you send it. Warnings fail the build.
- **Where things go:** rules and storage in `Planlayici.Core`, screen logic in `Planlayici.ViewModels`, and only drawing and system calls in the two apps.
- **Text:** write it in Turkish as `L.T("…")` or `{local:Tr '…'}` and add the English version to `EnglishTexts.cs`. A test fails if one is missing.
- **Never commit** Google client files, tokens or databases.

A release is made by raising `<Version>` in `Directory.Build.props`, updating `docs/surum-notlari.md` and pushing a matching `v1.2.3` tag.
