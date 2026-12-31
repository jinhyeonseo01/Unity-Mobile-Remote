import Foundation

public enum SessionState: Equatable {
    case idle
    case discovering
    case standby
    case connecting
    case streaming
    case stopped
    case error(String)
}

public protocol SessionTransport {
    func connect(host: String, port: Int)
    func disconnect()
    func send(_ message: ControlMessage)
}

public protocol SessionRtcTransport {
    func start()
    func stop()
    func applyRemoteOffer(_ sdp: String)
    func applyRemoteIce(candidate: String, sdpMid: String?, sdpMLineIndex: Int)
}

public final class SessionCoordinator {
    public private(set) var state: SessionState = .idle
    private let signaling: SessionTransport
    private let rtc: SessionRtcTransport

    public init(signaling: SessionTransport, rtc: SessionRtcTransport) {
        self.signaling = signaling
        self.rtc = rtc
    }

    public func startStandbyConnect(host: String, port: Int) {
        state = .connecting
        signaling.connect(host: host, port: port)
    }

    public func stop() {
        rtc.stop()
        signaling.disconnect()
        state = .stopped
    }
}
