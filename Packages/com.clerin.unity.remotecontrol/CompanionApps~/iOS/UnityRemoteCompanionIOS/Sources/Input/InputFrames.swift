import Foundation

public struct TouchPointPayload {
    public var touchId: Int32
    public var phase: UInt8
    public var flags: UInt8
    public var xNorm: Float
    public var yNorm: Float
    public var pressure: Float
    public var radiusXNorm: Float
    public var radiusYNorm: Float
}

public struct SensorFramePayload {
    public var hasAccel: Bool
    public var hasGyro: Bool
    public var hasAttitude: Bool
    public var accel: (Float, Float, Float)
    public var gyro: (Float, Float, Float)
    public var attitude: (Float, Float, Float, Float)
}
