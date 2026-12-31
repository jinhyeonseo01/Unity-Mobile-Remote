import Foundation

public struct ControlMessage: Codable {
    public var type: String
    public var sessionId: String?
    public var selectedDeviceId: String?
    public var clientId: String?
    public var deviceId: String?
    public var displayName: String?
    public var platform: String?
    public var appVersion: String?
    public var supportsTouch: Bool?
    public var supportsSensors: Bool?
    public var screenWidth: Int?
    public var screenHeight: Int?
    public var hostState: String?
    public var enableManualIpFallback: Bool?
    public var enableSensors: Int?
    public var decodeOnlyVideo: Int?
    public var videoBufferFrames: Int?
    public var videoBufferMs: Int?
    public var targetFrameRate: Int?
    public var pairingToken: String?
    public var pingId: String?
    public var hostTimestampMs: Int64?
    public var hostVideoFrameTimestampMs: Int64?
    public var hostVideoFrameSequence: Int64?
    public var clientReceiveTimestampMs: Int64?
    public var clientSendTimestampMs: Int64?
    public var clientDecodeTimestampMs: Int64?
    public var clientRenderTimestampMs: Int64?
    public var telemetryType: String?
    public var telemetryPayload: String?
    public var sdpType: String?
    public var sdp: String?
    public var candidate: String?
    public var sdpMid: String?
    public var sdpMLineIndex: Int?
    public var error: String?
}
