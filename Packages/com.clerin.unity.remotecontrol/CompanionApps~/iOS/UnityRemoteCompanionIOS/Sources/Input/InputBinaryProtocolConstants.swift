import Foundation

public enum InputBinaryProtocolConstants {
    public static let currentVersion: UInt8 = 2
    public static let headerSize: Int = 14
    public static let touchMessageType: UInt8 = 1
    public static let sensorMessageType: UInt8 = 2
    public static let keyMessageType: UInt8 = 3
    public static let pointerMessageType: UInt8 = 4
    public static let gamepadMessageType: UInt8 = 5
}
