// Tests of native/StreamedText.swift, which native/test.sh compiles with it into a program and runs. The file is named
// main.swift because only that file may hold top-level code. The program prints each failure and exits with 1 when there
// is one.

import Foundation

private var failures = 0

private func check(_ name: String, _ condition: Bool) {
    if condition {
        print("passed: \(name)")
    } else {
        failures += 1
        print("FAILED: \(name)")
    }
}

/// Feeds the snapshots in order and returns the pieces sent and whether the stream ended as sent.
private func stream(_ snapshots: [String]) -> (pieces: [String], endsAsSent: Bool, sent: String) {
    var text = StreamedText()
    let pieces = snapshots.compactMap { text.add($0) }
    return (pieces, text.endsAsSent, text.sent)
}

do {
    let result = stream(["Hel", "Hello", "Hello!"])
    check("Snapshots that extend the text send what each one adds", result.pieces == ["Hel", "lo", "!"])
    check("Snapshots that extend the text end as sent", result.endsAsSent)
}

do {
    let result = stream(["ab", "ab", "abc"])
    check("A snapshot that adds nothing sends nothing", result.pieces == ["ab", "c"])
    check("A snapshot that adds nothing still ends as sent", result.endsAsSent)
}

do {
    let result = stream(["abc", "abd", "abc and more"])
    check("A revision in the middle is skipped until a snapshot extends the sent text", result.pieces == ["abc", " and more"])
    check("A revision in the middle that the stream returns from ends as sent", result.endsAsSent)
}

do {
    let result = stream(["abc", "abd", "abd and more"])
    check("A revision after the last piece sent stops the pieces", result.pieces == ["abc"])
    check("A revision after the last piece sent does not end as sent", !result.endsAsSent)
}

do {
    let result = stream(["abc", "ab"])
    check("A final snapshot shorter than the sent text does not end as sent", !result.endsAsSent)
}

do {
    let result = stream([])
    check("An empty stream ends as sent", result.endsAsSent && result.pieces.isEmpty)
}

do {
    // U+0065 then U+0301 (a combining acute accent) joins the last letter: "cafe" becomes "café".
    let result = stream(["cafe", "cafe\u{301}", "cafe\u{301}!"])
    check("A combining mark that joins the last letter is sent", result.pieces == ["cafe", "\u{301}", "!"])
    check("A combining mark that joins the last letter ends as sent", result.endsAsSent)
}

do {
    // A family emoji streamed part by part: each zero-width joiner and person joins the cluster before it.
    let man = "\u{1F468}", zwj = "\u{200D}", woman = "\u{1F469}"
    let result = stream([man, man + zwj, man + zwj + woman, man + zwj + woman + " hi"])
    check("An emoji sequence streamed in parts is sent in full", result.pieces.joined() == man + zwj + woman + " hi")
    check("An emoji sequence streamed in parts ends as sent", result.endsAsSent)
}

if failures > 0 {
    print("\(failures) failed")
    exit(1)
}
print("All passed")
