-- tb_space → SpaceCache sidecar (Hitmap 구역 박스)
-- 가정 컬럼: SPACE_NAME, POSITION_X/Y/Z, SIZE_X/Y/Z (단위 mm)
-- 테이블이 없거나 이름이 다르면 Admin DDW Cache 시 Space 저장을 건너뛴다.
-- TRY_CONVERT / TRY_CAST 사용 금지.

SELECT
    CONVERT(nvarchar(256), SPACE_NAME) AS SpaceName,
    CONVERT(float, POSITION_X) AS PositionX,
    CONVERT(float, POSITION_Y) AS PositionY,
    CONVERT(float, POSITION_Z) AS PositionZ,
    CONVERT(float, SIZE_X) AS SizeX,
    CONVERT(float, SIZE_Y) AS SizeY,
    CONVERT(float, SIZE_Z) AS SizeZ
FROM tb_space WITH (NOLOCK)
WHERE SPACE_NAME IS NOT NULL;
