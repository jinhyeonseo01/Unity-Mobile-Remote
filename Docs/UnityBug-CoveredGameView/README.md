# Unity 버그 신고: Play 중 Game 탭이 가려지면 에디터 메모리가 폭증 (D3D12)

2027-01-01에 측정했다. 아래 영어 부분이 Unity에 낼 신고 내용이다.

- **내는 방법**: 재현 프로젝트를 연 에디터에서 Help > Report a Bug를 열고 영어 부분을 붙여 넣는다. Unity 계정이 필요하다.
- **재현 프로젝트**: 새 빈 프로젝트의 `Assets/Editor/`에 `CoverTest.cs`를 넣은 것이다. 프로젝트를 열면 스스로 Play하고, 끝나면 에디터를 닫는다.
- **주의**: 메모리가 초당 약 2GB씩 는다. 직접 재현할 때는 `run.ps1`로 실행한다. PC의 여유 메모리가 3.5GB 아래로 내려가면 시험을 멈추고, 1.8GB 아래면 시험용 에디터를 종료한다.
- **우리 쪽 대응**: `CoveredGameLimit.cs`가 연결 중에 게임을 약 60fps로 늦춘다. 임시 코드이고 Unity가 고치면 지운다. 지우기 전에 그때의 Unity에서 이 시험을 다시 돌려 본다.
- **공개된 이슈**: 2027-01-01에 이슈 트래커, 포럼, 6000.7과 Unity 7 베타 1, 2의 릴리스 노트에서 조건이 같은 것을 찾지 못했다. 비슷한 것은 있다.
  - [UUM-90988](https://issuetracker.unity.com/issues/6527/memory-leak-when-dispatching-compute-shaders-and-no-camera-is-rendering): Play 중 다른 탭을 최대화해 카메라가 그리지 않을 때, 컴퓨트 셰이더를 쓰면 에디터가 죽을 때까지 메모리가 는다(D3D12와 Vulkan). *Won't Fix*로 닫혔다. 우리 경우는 컴퓨트 셰이더가 없는 빈 프로젝트에서도 일어난다.
  - [UUM-86354](https://issuetracker.unity3d.com/issues/allocated-graphics-memory-does-not-get-released-when-the-editor-is-out-of-focus-while-using-d3d12-graphics-api): D3D12 에디터가 포커스를 잃으면 해제한 텍스처의 메모리가 쌓인다. 6.0~6.2에서 고쳐졌다.

```powershell
.\run.ps1 -unity "<Unity.exe 경로>" -proj "<재현 프로젝트 경로>" -api d3d12
```

---

## Title

[D3D12] Editor memory grows by about 2 GB per second in Play Mode while another tab covers the Game view

## Environment

- Unity 6000.7.1f1, Windows 11 (build 26200)
- NVIDIA GeForce RTX 4080 SUPER, driver 621.01, 64 GB RAM
- New empty project, Built-in Render Pipeline, default scene with one camera, no extra packages
- VSync count 1, `Application.targetFrameRate` -1

## Steps to reproduce

1. Create an empty project and make sure the editor runs on Direct3D 12.
2. Dock the Game view in the same tab group as another window, such as Project.
3. Enter Play Mode.
4. Click the other tab so that it covers the Game view.
5. Watch the private memory of Unity.exe in Task Manager.

The attached `CoverTest.cs` does this by itself when it is in `Assets/Editor`. It also covers the view with the frame rate held near 60 fps for comparison.

## Actual result

The game runs without a frame rate limit (about 3,000 fps here) and the editor's private memory grows by about 2 GB per second. In one run the growth began only a few seconds after the view was covered.

## Expected result

Memory stays flat, as it does on Direct3D 11.

## Measurements in the empty project

| Graphics API | Game view | Frame rate | Editor private memory |
|---|---|---|---|
| Direct3D 12 | visible | about 1,000 fps | flat at 4.5 GB after the first 3 s |
| Direct3D 12 | covered | uncapped, about 3,000 fps | 4.60 to 6.94 GB in 0.9 s, then stopped by our memory guard |
| Direct3D 12 | covered (second run) | uncapped, about 3,000 fps | 5.15 to 6.84 GB in 0.8 s, then stopped by our memory guard |
| Direct3D 12 | covered | held near 60 fps | flat for 11 s |
| Direct3D 11 | covered | uncapped, about 3,800 fps | flat for 12 s |

- The 60 fps rows use `Thread.Sleep(16)` in `EditorApplication.update`. Nothing else differs.
- Unity's own counters do not show the growth. `Profiler.GetTotalReservedMemoryLong` rose by 0.5 GB at most and `Profiler.GetAllocatedMemoryForGraphicsDriver` did not rise.
- We stopped every uncapped Direct3D 12 run after 1 to 2 s of growth to protect the PC, so we do not know where it ends in the empty project.

## Seen in a real project (URP, same PC and Unity version)

- Covered on Direct3D 12 at about 2,000 fps, the editor grew by 9.4 GB in about 6 s. In a longer session it went from 7.5 GB to about 50 GB in a little over a minute.
- Calling `PlayModeView.RenderView` by hand for every covered frame did not help: 1,800 fps and about 1.2 GB per second.
- Showing the Game view again released the memory within about 2 s in that test. In the empty project it stayed allocated until Play Mode ended.

## Not tested

Other GPUs, other Unity versions, and whether the growth in the empty project continues until the editor crashes.

## Workaround

Keep the Game view visible, limit the frame rate, or start the editor with `-force-d3d11`.
