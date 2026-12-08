// The text of a streamed response, turned from the framework's snapshots into the pieces sent to .NET.
//
// The framework yields the whole text so far with each snapshot, and `IChatClient` streaming can only add text, so only
// what a snapshot adds to the text already sent is sent. A snapshot that does not extend the sent text (the framework
// revised earlier text) is skipped, and the next one that does extend it continues from there. When the response ends
// on a revision, no later snapshot extends the sent text, so what the caller received differs from the final response;
// `endsAsSent` reports that.
//
// It depends on nothing but the standard library, so native/test.sh tests it without the model.

struct StreamedText {
    /// The text sent so far.
    private(set) var sent = ""

    /// The last snapshot, which is the final response once the stream has ended.
    private(set) var last = ""

    private var sentScalars = 0

    /// Takes the next snapshot and returns the piece to send, or nil when there is nothing to send.
    ///
    /// The text is compared by Unicode scalar, not by `Character`: a scalar that joins the one before it (a combining
    /// mark, or the next part of an emoji sequence) changes the last `Character` of the sent text, so a snapshot that
    /// only adds to it would not count as extending it.
    mutating func add(_ snapshot: String) -> String? {
        last = snapshot
        let scalars = snapshot.unicodeScalars
        guard scalars.count > sentScalars, scalars.starts(with: sent.unicodeScalars) else { return nil }
        let piece = String(String.UnicodeScalarView(scalars.dropFirst(sentScalars)))
        sent = snapshot
        sentScalars = scalars.count
        return piece
    }

    /// Whether the text sent is the final response, which is not so when the framework revised text already sent.
    var endsAsSent: Bool {
        last.unicodeScalars.elementsEqual(sent.unicodeScalars)
    }
}
