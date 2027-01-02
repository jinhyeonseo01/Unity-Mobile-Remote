cmake_minimum_required(VERSION 3.24)
project(UnityRemoteEncoder CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")  # no VC++ redistributable needed
set(UNITY_PLUGIN_API "" CACHE PATH "<Unity editor>/Data/PluginAPI")
if(NOT EXISTS "${UNITY_PLUGIN_API}/IUnityInterface.h")
  message(FATAL_ERROR "Pass -DUNITY_PLUGIN_API=<Unity editor>/Data/PluginAPI")
endif()

add_compile_definitions(_CRT_SECURE_NO_WARNINGS UNICODE _UNICODE WIN32_LEAN_AND_MEAN)
add_compile_options(/W4 /utf-8)

add_library(encoder_core STATIC src/H264Encoder.cpp src/FrameSource.cpp)
target_include_directories(encoder_core PUBLIC src)
target_link_libraries(encoder_core PUBLIC d3d11 d3d12 dxgi mfplat mfuuid strmiids ole32 oleaut32)

add_library(UnityRemoteEncoder SHARED src/Plugin.cpp)
target_include_directories(UnityRemoteEncoder PRIVATE "${UNITY_PLUGIN_API}")
target_link_libraries(UnityRemoteEncoder PRIVATE encoder_core)

add_executable(encoder_test test/EncoderTest.cpp)
target_link_libraries(encoder_test PRIVATE encoder_core winmm pdh)
