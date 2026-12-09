# 🫚 생강집 GingerZip

빠르고 깔끔한 Windows 압축 프로그램. 7-Zip 엔진 위에 만든 무료 오픈소스(MIT).

- **모든 형식**: zip · 7z · rar · tar · gz · bz2 · xz · zst · iso · cab · wim · dmg · vhd · deb · rpm 외 30여 가지 (풀기). 만들기: zip · 7z · tar · gz · xz · zst
- **병렬 압축 해제**: 압축 파일 여러 개를 끌어다 놓으면 코어 수에 맞춰 동시에 풉니다. 파일 하나도 7-Zip 멀티스레드로 풉니다.
- **기본 프로그램 · 오른쪽 클릭 메뉴**: 설정 ⚙ → 「기본 프로그램으로 등록」. 관리자 권한 없이 현재 사용자에만 등록합니다. 탐색기에서 「생강집: 여기에 풀기 / 폴더로 풀기 / 생강집으로 압축」.
- 비밀번호(AES-256, 7z 파일 이름 숨기기) · 분할 압축 · 압축 검사 · 목록 검색 · 두 번 눌러 미리 열기

![병렬 풀기](docs/batch.png)

![목록](docs/list.png)

## 빌드
```
dotnet publish src/GingerZip -c Release -o publish
```
`src/GingerZip/engine/` 에 7-Zip 의 `7z.exe`, `7z.dll` 을 넣으면 함께 배포됩니다(없으면 설치된 7-Zip 을 씁니다). GitHub Actions(`.github/workflows/build.yml`)가 자동으로 받아 넣습니다.

## 코드 서명
릴리스는 [SignPath Foundation](https://signpath.org) 무료 오픈소스 코드 서명으로 서명할 예정입니다.
