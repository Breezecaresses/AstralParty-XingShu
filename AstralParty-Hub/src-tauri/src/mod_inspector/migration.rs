//! Unity 2022 SerializedFile validation and channel migration.
//! The caller authenticates the original bundle(s) against their own catalog.
//! No path, script, external dependency or object type is inferred from a mod name.
use super::*;
use std::ops::Range;

type Pointer = (i32, i64);

#[derive(Default)]
pub(super) struct Layout {
    fields: Vec<Range<usize>>,
    references: Vec<Pointer>,
    managed: Vec<i64>,
    registry: HashSet<i64>,
}

struct Walker<'a, 'b> {
    r: BinReader<'a>,
    sf: &'b ParsedSerializedFile,
    local: &'b HashSet<i64>,
    fs: &'b UnityFsParsed,
    layout: Layout,
    budget: usize,
}

fn check_stream(fs: &UnityFsParsed, path: &str, offset: u64, size: u64) -> Result<(), String> {
    if path.is_empty() && size == 0 && offset == 0 {
        return Ok(());
    }
    let stream = fs
        .nodes
        .iter()
        .find(|n| {
            n.path.ends_with(".resS")
                && n.nflags == 0
                && (path == n.path
                    || n.path
                        .strip_suffix(".resS")
                        .is_some_and(|cab| path == format!("archive:/{cab}/{}", n.path)))
        })
        .ok_or("Texture2D 流未指向本容器的资源节点")?;
    if size == 0 || offset.saturating_add(size) > stream.size as u64 {
        return Err("Texture2D 流数据越界".into());
    }
    Ok(())
}

impl Walker<'_, '_> {
    fn visit(&mut self, node: &TypeNode, depth: usize) -> Result<(), String> {
        if depth > 80 || self.budget == 0 {
            return Err("Unity 对象嵌套或成员数超限".into());
        }
        self.budget -= 1;
        match node.type_name.as_str() {
            // Unity stores binary protobufs and managed DLLs in TextAsset.m_Script.
            "string" if node.name == "m_Script" => {
                let n = self.r.read_u32()? as usize;
                self.r.read_bytes(n)?;
                self.r.read_bytes((4 - self.r.pos % 4) % 4)?;
            }
            "string" => {
                self.r.read_len_string_aligned()?;
            }
            "TypelessData" => {
                let n = self.r.read_u32()? as usize;
                self.r.read_bytes(n)?;
            }
            "StreamingInfo" => {
                let offset = self.r.read_u64()?;
                let size = self.r.read_u32()? as u64;
                let path = self.r.read_len_string_aligned()?;
                check_stream(self.fs, &path, offset, size)?;
            }
            "managedReference" => {
                self.layout.managed.push(self.r.read_i64()?);
            }
            "ReferencedObject" => {
                let rid = self.r.read_i64()?;
                if !self.layout.registry.insert(rid) {
                    return Err("重复的托管引用编号".into());
                }
                let name = [
                    self.r.read_len_string_aligned()?,
                    self.r.read_len_string_aligned()?,
                    self.r.read_len_string_aligned()?,
                ];
                let sf = self.sf;
                let mut candidates = sf
                    .ref_types
                    .iter()
                    .filter(|t| t.managed_name.as_ref() == Some(&name));
                let ty = candidates.next().ok_or("未知托管引用类型")?;
                if candidates.next().is_some() || ty.nodes.len() != 1 {
                    return Err("托管引用类型不唯一".into());
                }
                self.visit(&ty.nodes[0], depth + 1)?;
            }
            name if name.starts_with("PPtr<") => {
                let file = self.r.read_i32()?;
                let path = self.r.read_i64()?;
                if file < 0
                    || file as usize > self.sf.externals.len()
                    || (file == 0 && path != 0 && !self.local.contains(&path))
                    || (file != 0 && path == 0)
                    || self.layout.references.len() >= 500_000
                {
                    return Err("Unity 对象引用无效或过多".into());
                }
                self.layout.references.push((file, path));
            }
            _ if node.is_array => {
                let [_, element] = node.children.as_slice() else {
                    return Err("Unity 数组类型不完整".into());
                };
                let count = self.r.read_u32()? as usize;
                if element.children.is_empty() && element.byte_size > 0 {
                    self.r
                        .read_bytes(count.saturating_mul(element.byte_size as usize))?;
                } else {
                    if count > self.r.remaining() || count > self.budget {
                        return Err("Unity 数组长度异常".into());
                    }
                    for _ in 0..count {
                        self.visit(element, depth + 1)?;
                    }
                }
            }
            _ if node.children.is_empty() => {
                let size = usize::try_from(node.byte_size).map_err(|_| "无法验证变长字段")?;
                self.r.read_bytes(size)?;
            }
            _ => {
                for child in &node.children {
                    let start = self.r.pos;
                    self.visit(child, depth + 1)?;
                    if depth == 0 {
                        self.layout.fields.push(start..self.r.pos);
                    }
                }
            }
        }
        if node.align_after {
            self.r.read_bytes((4 - self.r.pos % 4) % 4)?;
        }
        Ok(())
    }
}

pub(super) fn check_layout(
    raw: &[u8],
    ty: &SerializedTypeEntry,
    sf: &ParsedSerializedFile,
    local: &HashSet<i64>,
    fs: &UnityFsParsed,
) -> Result<Layout, String> {
    let Some(node) = ty.nodes.first() else {
        // Stripped builds can be inventoried by their object table. They are never
        // used to migrate objects. Check the known 2022 texture format separately.
        if ty.class_id == 28 {
            let texture = parse_texture2d_fallback_2022(raw, sf.little_endian)?;
            if texture.width <= 0
                || texture.height <= 0
                || (texture.image_data.is_empty() && texture.stream_size == 0)
            {
                return Err("Texture2D 尺寸或数据无效".into());
            }
            check_stream(
                fs,
                &texture.stream_path,
                texture.stream_offset,
                texture.stream_size as u64,
            )?;
        }
        return Ok(Layout::default());
    };
    let mut walker = Walker {
        r: BinReader::new(raw, !sf.little_endian),
        sf,
        local,
        fs,
        layout: Layout::default(),
        budget: 4_000_000,
    };
    walker.visit(node, 0)?;
    if walker.r.remaining() != 0 {
        return Err(format!("{} 对象存在未解析数据", node.type_name));
    }
    if walker
        .layout
        .managed
        .iter()
        .any(|id| *id >= 0 && !walker.layout.registry.contains(id))
    {
        return Err("托管引用缺少对应对象".into());
    }
    if ty.class_id == 114 {
        let script = sf
            .scripts
            .get(ty.script_index as usize)
            .ok_or("缺少 MonoBehaviour 脚本引用")?;
        if walker.layout.references.get(1) != Some(script) {
            return Err("MonoBehaviour 脚本与引用表不符".into());
        }
    }
    Ok(walker.layout)
}

struct Bundle {
    fs: UnityFsParsed,
    cab: usize,
    sf: ParsedSerializedFile,
    ids: HashMap<i64, usize>,
    layouts: Vec<Layout>,
}

impl Bundle {
    fn load(bytes: &[u8]) -> Result<Self, String> {
        let fs = parse_unityfs(bytes, false)?;
        let cab = fs
            .nodes
            .iter()
            .position(|n| n.nflags == 4)
            .ok_or("未找到序列化节点")?;
        if fs.nodes.len() > 2
            || fs.nodes.iter().enumerate().any(|(i, n)| {
                i != cab && (n.nflags != 0 || n.path != format!("{}.resS", fs.nodes[cab].path))
            })
        {
            return Err("仅支持一个序列化节点及其同名纹理流".into());
        }
        let node = &fs.nodes[cab];
        let raw = &fs.stream[node.offset..node.offset + node.size];
        let sf = parse_serialized_file(raw)?;
        // Managed reference entries for CriSerializedBytesAssetImpl have zero
        // hashes on both official channels. Match their full type identity,
        // tree and instance IDs independently of script hashes.
        let missing_type = sf.types.iter().any(|t| {
            t.stripped
                || t.nodes.is_empty()
                || t.type_hash == [0; 16]
                || t.script_id == Some([0; 16])
        });
        let missing_reference = sf.ref_types.iter().any(|t| {
            t.stripped
                || t.nodes.is_empty()
                || t.managed_name
                    .as_ref()
                    .is_none_or(|[class, _, assembly]| class.is_empty() || assembly.is_empty())
        });
        if sf.version != 22
            || !sf.little_endian
            || sf.platform != 19
            || !sf.engine.starts_with("2022.")
            || missing_type
            || missing_reference
        {
            return Err("迁移要求可校验的 PC Unity 2022 类型树与脚本标识".into());
        }
        let local: HashSet<_> = sf.objects.iter().map(|o| o.path_id).collect();
        let mut ids = HashMap::new();
        let mut layouts = Vec::new();
        for (i, obj) in sf.objects.iter().enumerate() {
            let ty = &sf.types[obj.type_id];
            if !matches!(ty.class_id, 28 | 74 | 91 | 114 | 142 | 213) {
                return Err("容器包含未支持的迁移对象".into());
            }
            let data = sf.object_data(raw, obj);
            if ty.class_id == 114 && contains_apenc_magic(data) {
                return Err("不支持迁移 APENC01 加密资源".into());
            }
            layouts.push(check_layout(data, ty, &sf, &local, &fs)?);
            ids.insert(obj.path_id, i);
        }
        Ok(Self {
            fs,
            cab,
            sf,
            ids,
            layouts,
        })
    }

    fn name(&self) -> &str {
        &self.fs.nodes[self.cab].path
    }

    fn raw(&self, index: usize) -> &[u8] {
        let n = &self.fs.nodes[self.cab];
        self.sf.object_data(
            &self.fs.stream[n.offset..n.offset + n.size],
            &self.sf.objects[index],
        )
    }

    fn ty(&self, index: usize) -> &SerializedTypeEntry {
        &self.sf.types[self.sf.objects[index].type_id]
    }

    fn stream(&self) -> Option<&[u8]> {
        self.fs
            .nodes
            .iter()
            .find(|n| n.nflags == 0)
            .map(|n| &self.fs.stream[n.offset..n.offset + n.size])
    }

    fn unique(&self, cid: i32) -> Result<usize, String> {
        let mut matching = (0..self.sf.objects.len()).filter(|&i| self.ty(i).class_id == cid);
        let index = matching.next().ok_or("缺少指定的迁移对象")?;
        if matching.next().is_some() {
            return Err("迁移对象不唯一".into());
        }
        Ok(index)
    }

    fn field(&self, index: usize, name: &str) -> Result<&[u8], String> {
        let fields = &self.ty(index).nodes[0].children;
        let mut positions = fields.iter().enumerate().filter(|(_, c)| c.name == name);
        let (pos, _) = positions
            .next()
            .ok_or_else(|| format!("缺少必要字段 {name}"))?;
        if positions.next().is_some() {
            return Err(format!("重复字段 {name}"));
        }
        let range = self.layouts[index]
            .fields
            .get(pos)
            .ok_or("对象字段边界缺失")?;
        Ok(&self.raw(index)[range.clone()])
    }

    fn label(&self, index: usize) -> Result<String, String> {
        BinReader::new(self.field(index, "m_Name")?, false).read_len_string_aligned()
    }

    fn same_types(&self, other: &Self) -> Result<(), String> {
        let (a, b) = (&self.sf, &other.sf);
        if a.engine != b.engine
            || a.scripts != b.scripts
            || a.types != b.types
            || a.ref_types != b.ref_types
            || a.external_ids != b.external_ids
            || self.fs.engine_ver != other.fs.engine_ver
            || self.fs.player_ver != other.fs.player_ver
        {
            return Err("引擎、类型树、脚本或外部引用标识不一致".into());
        }
        Ok(())
    }
}

fn check_bank(raw: &[u8]) -> Result<(Vec<u8>, Vec<u32>), String> {
    let mut wrapper = BinReader::new(raw, false);
    let len = wrapper.read_u32()? as usize;
    let mut bank = BinReader::new(wrapper.read_bytes(len)?, false);
    let mut chunks = HashMap::new();
    if !bank.data.starts_with(b"BKHD") {
        return Err("语音音库缺少 BKHD".into());
    }
    while bank.remaining() > 0 {
        let id = bank.read_bytes(4)?;
        let size = bank.read_u32()? as usize;
        if chunks.insert(id, bank.read_bytes(size)?).is_some() {
            return Err("语音音库包含重复区块".into());
        }
    }
    let header = chunks
        .get(b"BKHD".as_slice())
        .filter(|h| h.len() >= 12)
        .ok_or("音库头过短")?;
    let media = chunks.get(b"DATA".as_slice()).ok_or("缺少音库数据")?;
    let mut index = BinReader::new(chunks.get(b"DIDX".as_slice()).ok_or("缺少音库索引")?, false);
    let mut ids = Vec::new();
    while index.remaining() > 0 {
        ids.push(index.read_u32()?);
        let off = index.read_u32()? as usize;
        let size = index.read_u32()? as usize;
        if !media
            .get(off..off.saturating_add(size))
            .is_some_and(|v| v.starts_with(b"RIFF"))
        {
            return Err("语音音库索引越界或音频格式不符".into());
        }
    }
    if ids.is_empty() {
        return Err("音库不含音轨".into());
    }
    Ok((header[..12].to_vec(), ids))
}

fn check_script(t: &Bundle, ti: usize, m: &Bundle, mi: usize) -> Result<(), String> {
    if t.raw(ti).len() < 32
        || m.raw(mi).len() < 32
        || t.raw(ti)[..28] != m.raw(mi)[..28]
        || t.label(ti)?.is_empty()
        || t.label(ti)? != m.label(mi)?
        || t.layouts[ti].references != m.layouts[mi].references
        || t.layouts[ti].managed != m.layouts[mi].managed
        || t.layouts[ti].registry != m.layouts[mi].registry
    {
        return Err("脚本名称、头部或引用发生变化".into());
    }
    if t.ty(ti).nodes[0]
        .children
        .iter()
        .any(|c| c.name == "RawData")
    {
        for field in ["language", "eventNames"] {
            if t.field(ti, field)? != m.field(mi, field)? {
                return Err("语音语言或事件表发生变化".into());
            }
        }
        if check_bank(t.field(ti, "RawData")?)? != check_bank(m.field(mi, "RawData")?)? {
            return Err("音库版本、编号、语言或音轨 ID 不一致".into());
        }
    }
    Ok(())
}

// The supported Addressables groups have one container entry spanning the
// complete preload table. Copy only verified local sprite additions into that
// range. CAB dependencies, bundle names and all other fields come from target.
fn asset_fields(b: &Bundle, i: usize) -> Result<(usize, usize), String> {
    let count = b.field(i, "m_PreloadTable")?;
    let n = BinReader::new(count, false).read_u32()? as usize;
    let mut entry = BinReader::new(b.field(i, "m_Container")?, false);
    if entry.read_u32()? != 1
        || entry.read_len_string_aligned()?.is_empty()
        || entry.read_u32()? != 0
        || entry.read_u32()? as usize != n
        || entry.remaining() != 12
        || count.len() != 4 + n * 12
    {
        return Err("不支持多入口或不完整的预加载表".into());
    }
    let mut deps = BinReader::new(b.field(i, "m_Dependencies")?, false);
    let mut names: Vec<_> =
        b.sf.externals
            .iter()
            .map(|s| s.rsplit('/').next().unwrap_or("").to_ascii_lowercase())
            .collect();
    names.sort();
    if deps.read_u32()? as usize != names.len() {
        return Err("AssetBundle 依赖数量与外部引用表不符".into());
    }
    for name in names {
        if deps.read_len_string_aligned()? != name {
            return Err("AssetBundle 依赖与外部引用表不符".into());
        }
    }
    if b.field(i, "m_Name")? != b.field(i, "m_AssetBundleName")? || b.label(i)?.is_empty() {
        return Err("AssetBundle 入口名不一致".into());
    }
    Ok((n, entry.pos - 4))
}

fn asset_object(t: &Bundle, m: &Bundle, added: &HashSet<i64>) -> Result<Vec<u8>, String> {
    let ti = t.unique(142)?;
    let mi = m.unique(142)?;
    let (a, offset) = asset_fields(t, ti)?;
    let (b, mod_offset) = asset_fields(m, mi)?;
    let before = t.field(ti, "m_PreloadTable")?;
    let after = m.field(mi, "m_PreloadTable")?;
    if b != a + added.len() || offset != mod_offset || after[4..before.len()] != before[4..] {
        return Err("预加载对象顺序或数量改变".into());
    }
    let mut missing = added.clone();
    let mut extra = BinReader::new(&after[before.len()..], false);
    while extra.remaining() > 0 {
        if extra.read_i32()? != 0 || !missing.remove(&extra.read_i64()?) {
            return Err("预加载表新增了未核实的引用".into());
        }
    }
    let mut out = Vec::new();
    for field in &t.ty(ti).nodes[0].children {
        let name = field.name.as_str();
        let data = t.field(ti, name)?;
        let payload = m.field(mi, name)?;
        match name {
            "m_PreloadTable" => out.extend_from_slice(after),
            "m_Container" => {
                let mut expected = data.to_vec();
                expected[offset..offset + 4].copy_from_slice(&(b as u32).to_le_bytes());
                if expected.as_slice() != payload {
                    return Err("AssetBundle 入口资源或指针有变".into());
                }
                out.extend_from_slice(&expected);
            }
            "m_Name" | "m_AssetBundleName" | "m_Dependencies" => out.extend_from_slice(data),
            _ if data == payload => out.extend_from_slice(data),
            _ => return Err(format!("无法迁移改动的 AssetBundle 字段 {name}")),
        }
    }
    Ok(out)
}

fn check_externals(t: &Bundle, source: &[String]) -> Result<(), String> {
    if source.len() != t.sf.externals.len()
        || source.iter().collect::<HashSet<_>>().len() != source.len()
    {
        return Err("外部依赖表长度异常或存在重复项".into());
    }
    let mut changes = 0;
    for (i, (a, b)) in source.iter().zip(&t.sf.externals).enumerate() {
        if a != b {
            changes += 1;
            if changes > 1
                || source.contains(b)
                || t.sf.externals.contains(a)
                || !t.sf.scripts.iter().any(|&(file, _)| file == i as i32 + 1)
            {
                return Err("外部引用顺序或脚本以外的依赖改变".into());
            }
        }
    }
    Ok(())
}

#[cfg(test)]
fn checked_originals(t: &Bundle, s: &Bundle) -> Result<(), String> {
    t.same_types(s)?;
    check_externals(t, &s.sf.externals)?;
    if t.ids.len() != s.ids.len() || t.stream() != s.stream() {
        return Err("两渠道原件的对象数或纹理流有变".into());
    }
    for (&id, &ti) in &t.ids {
        let &si = s.ids.get(&id).ok_or("两渠道原件对象编号不同")?;
        if t.sf.objects[ti].type_id != s.sf.objects[si].type_id
            || (t.ty(ti).class_id != 142 && t.raw(ti) != s.raw(si))
        {
            return Err("两渠道原件的对象类型或数据不一致".into());
        }
    }
    asset_object(t, s, &HashSet::new())?;
    Ok(())
}

fn migrate(
    t: Bundle,
    mut m: Bundle,
    source_cab: &str,
    externals: &[String],
    name: &str,
) -> Result<Vec<u8>, String> {
    t.same_types(&m)?;
    check_externals(&t, externals)?;
    if m.name() != source_cab || m.sf.externals != externals || m.label(m.unique(142)?)? != name {
        return Err("模组的 CAB、分组名或依赖不属于已核验的源容器".into());
    }
    if m.stream().is_some() != t.stream().is_some()
        || (m.stream().is_some() && m.name() != t.name())
    {
        return Err("无法验证两渠道的外部纹理流".into());
    }
    for (&id, &ti) in &t.ids {
        let &mi = m.ids.get(&id).ok_or("模组删除了原件对象")?;
        if t.sf.objects[ti].type_id != m.sf.objects[mi].type_id {
            return Err("模组更改了对象类型".into());
        }
    }
    let mut added = HashSet::new();
    let mut referenced = HashSet::new();
    for (mi, obj) in m.sf.objects.iter().enumerate() {
        let class = m.ty(mi).class_id;
        let old = t.ids.get(&obj.path_id).copied();
        let refs = &m.layouts[mi].references;
        if let Some(ti) = old {
            if class == 142 {
                continue;
            }
            if class == 74 {
                for &(file, path) in refs {
                    if file == 0 && path != 0 {
                        if m.ty(m.ids[&path]).class_id != 213 {
                            return Err("动画帧引用不是本地 Sprite".into());
                        }
                        referenced.insert(path);
                    }
                }
            }
            if t.raw(ti) == m.raw(mi) {
                continue;
            }
            if class == 114 {
                check_script(&t, ti, &m, mi)?;
                continue;
            }
            if !matches!(class, 28 | 74 | 213)
                || t.label(ti)? != m.label(mi)?
                || m.label(mi)?.is_empty()
            {
                return Err("模组对象名称或不支持改写的对象有变".into());
            }
            let original = &t.layouts[ti].references;
            if !original
                .iter()
                .filter(|p| p.0 != 0)
                .eq(refs.iter().filter(|p| p.0 != 0))
            {
                return Err("模组更改了外部指针".into());
            }
        } else {
            if class != 213 || m.label(mi)?.is_empty() {
                return Err("仅支持新增可核验的精灵帧".into());
            }
            added.insert(obj.path_id);
        }
        if class == 213 {
            let mut has_texture = false;
            for &(file, path) in refs {
                if path == 0 {
                    continue;
                }
                if file != 0 || m.ty(m.ids[&path]).class_id != 28 {
                    return Err("精灵未指向本地纹理".into());
                }
                has_texture = true;
            }
            if !has_texture {
                return Err("精灵缺少纹理".into());
            }
        }
    }
    if !added.is_subset(&referenced) {
        return Err("新增精灵未被动画引用".into());
    }
    let asset = asset_object(&t, &m, &added)?;
    let new_cab = rebuild_cab(&t, &m, &asset)?;
    // The .resS node was checked against every StreamingInfo. Only the local
    // serialized node name may differ (e.g. voice banks).
    m.fs.nodes[m.cab].path = t.name().to_owned();
    m.fs.format_ver = t.fs.format_ver;
    drop(t);
    let result = pack_unityfs(&m.fs, m.cab, &new_cab)?;
    drop(m);
    inspect_bundle_contents(&result)?;
    Ok(result)
}

fn rebuild_cab(t: &Bundle, m: &Bundle, asset: &[u8]) -> Result<Vec<u8>, String> {
    let n = &t.fs.nodes[t.cab];
    let raw = &t.fs.stream[n.offset..n.offset + n.size];
    let sf = &t.sf;
    let mut out = raw[..sf.object_table_offset].to_vec();
    let count = m.sf.objects.len();
    out[sf.object_count_offset..sf.object_count_offset + 4]
        .copy_from_slice(&(count as u32).to_le_bytes());
    out.resize(sf.object_table_offset + count * 24, 0);
    out.extend_from_slice(&raw[sf.object_table_offset + sf.objects.len() * 24..sf.metadata_end]);
    let meta = (out.len() - 48) as u32;
    let data = out.len().next_multiple_of(16);
    out.resize(data, 0);
    for (index, obj) in m.sf.objects.iter().enumerate() {
        let body = if m.ty(index).class_id == 142 {
            asset
        } else {
            m.raw(index)
        };
        let p = sf.object_table_offset + index * 24;
        let start = out.len().next_multiple_of(8);
        out.resize(start, 0);
        out[p..p + 8].copy_from_slice(&obj.path_id.to_le_bytes());
        out[p + 8..p + 16].copy_from_slice(&((start - data) as u64).to_le_bytes());
        out[p + 16..p + 20].copy_from_slice(&(body.len() as u32).to_le_bytes());
        out[p + 20..p + 24].copy_from_slice(&(obj.type_id as u32).to_le_bytes());
        out.extend_from_slice(body);
    }
    let len = out.len() as u64;
    out[20..24].copy_from_slice(&meta.to_be_bytes());
    out[24..32].copy_from_slice(&len.to_be_bytes());
    out[32..40].copy_from_slice(&(data as u64).to_be_bytes());
    Ok(out)
}

#[cfg(test)]
pub(crate) fn migrate_channel_bundle(
    source: &[u8],
    target: &[u8],
    payload: &[u8],
) -> Result<Vec<u8>, String> {
    let target = Bundle::load(target)?;
    let source = Bundle::load(source)?;
    checked_originals(&target, &source)?;
    let name = source.label(source.unique(142)?)?;
    let cab = source.name().to_owned();
    let externals = source.sf.externals.clone();
    drop(source);
    migrate(target, Bundle::load(payload)?, &cab, &externals, &name)
}

/// Only call after matching the full target digest in the verified channel pair
/// table. The supplied source descriptors belong to that same table row.
pub(crate) fn migrate_verified_pair(
    target: &[u8],
    payload: &[u8],
    source_cab: &str,
    source_externals: &[String],
    source_bundle_name: &str,
) -> Result<Vec<u8>, String> {
    migrate(
        Bundle::load(target)?,
        Bundle::load(payload)?,
        source_cab,
        source_externals,
        source_bundle_name,
    )
}

pub(crate) fn migrate_single_monobehaviour_bundle(
    vanilla_raw: &[u8],
    mod_raw: &[u8],
) -> Result<Vec<u8>, String> {
    let t = Bundle::load(vanilla_raw)?;
    let m = Bundle::load(mod_raw)?;
    t.same_types(&m)?;
    let ti = t.unique(114)?;
    let mi = m.unique(114)?;
    if t.sf.externals != m.sf.externals
        || t.stream().is_some()
        || m.stream().is_some()
        || t.ids.len() != m.ids.len()
        || t.ids.len() > 2
        || t.sf.objects[ti].path_id != m.sf.objects[mi].path_id
        || t.sf.objects[ti].type_id != m.sf.objects[mi].type_id
    {
        return Err("单脚本迁移的对象编号、类型、依赖或附带资源不一致".into());
    }
    if t.ids.len() == 2 {
        let ta = t.unique(142)?;
        let ma = m.unique(142)?;
        if t.sf.objects[ta].path_id != m.sf.objects[ma].path_id || t.label(ta)? != m.label(ma)? {
            return Err("单脚本迁移的入口信息不一致".into());
        }
        asset_object(&t, &m, &HashSet::new())?;
    }
    check_script(&t, ti, &m, mi)?;
    let n = &t.fs.nodes[t.cab];
    let result = replace_object_in_unityfs(
        &t.fs,
        t.cab,
        &t.fs.stream[n.offset..n.offset + n.size],
        &t.sf,
        ti,
        m.raw(mi),
    )?;
    inspect_bundle_contents(&result)?;
    Ok(result)
}
