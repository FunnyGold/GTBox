# GTBox 1.85.16 更新说明

- 边界清零B阶段第三批：项目规范化哈希改结构化 JSON 解析（递归键排序、数组保序、仅忽略根 UpdatedAt/Revision 大小写变体），不再用文本正则；严格检测非对象根/损坏 JSON/非法 Revision；NextRevision 防止 long.MaxValue 回绕；RestoreBackup 对当前/备份严格校验。
- 包含1.85.15及全部此前改进；其余边界见验收文档第165节。
