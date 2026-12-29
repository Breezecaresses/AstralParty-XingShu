//! Reads the bundle that carries the game's managed programs and rebuilds it with the plugin added.
//! The layout is taken from the bundle itself; anything it does not describe is refused, not guessed.
use super::*;

// Fixed by the released plugin packages; the game never uses this number itself.
const PLUGIN_PATH_ID: i64 = 99_992_000;
const PLUGIN_NAME: &str = "XingShu.Runtime.dll";
const GAME_NAME: &str = "AstralParty.Runtime.dll";
const OBJECT_ENTRY: usize = 24;

const TEXT_FIELDS: &[(&str, &str)] = &[("m_Name", STRING), ("m_Script", STRING)];
const STRING: &str = "string{Array!{int:4,char:1}}";
// Only the fields up to the container are read by hand; the type tree walk covers the rest.
const ENTRY_FIELDS: &[(&str, &str)] = &[
    ("m_Name", STRING),
    ("m_PreloadTable", "vector{Array!{int:4,PPtr<Object>{int:4,SInt64:8}}}"),
    (
        "m_Container",
        "map{Array{int:4,pair{string{Array!{int:4,char:1}},AssetInfo{int:4,int:4,PPtr<Object>{int:4,SInt64:8}}}}}",
    ),
];

fn unsupported(detail: impl Into<String>) -> HubError {
    HubError::new("RUNTIME_BUNDLE_UNSUPPORTED", detail, "LAUNCHER").with_recoverable(true)
}

fn already_modified(detail: impl Into<String>) -> HubError {
    HubError::new("RUNTIME_BUNDLE_MODIFIED", detail, "LAUNCHER").with_recoverable(true)
}

struct RuntimeBundle {
    fs: UnityFsParsed,
    sf: ParsedSerializedFile,
    // Index of the only AssetBundle object. Every other object is a TextAsset.
    entry: usize,
}

impl RuntimeBundle {
    fn load(raw: &[u8]) -> Result<Self, String> {
        let fs = parse_unityfs(raw, false)?;
        inspect_parsed(&fs, None)?;
        let [node] = fs.nodes.as_slice() else {
            return Err("游戏程序包应只有一个序列化节点".into());
        };
        let sf = parse_serialized_file(&fs.stream[node.offset..node.offset + node.size])?;
        let mut entry = None;
        for (index, object) in sf.objects.iter().enumerate() {
            match sf.types[object.type_id].class_id {
                49 => {}
                142 if entry.is_none() => entry = Some(index),
                _ => return Err("游戏程序包包含未支持的对象".into()),
            }
        }
        let entry = entry.ok_or("游戏程序包缺少资源入口")?;
        Ok(Self { fs, sf, entry })
    }

    fn cab(&self) -> &[u8] {
        let node = &self.fs.nodes[0];
        &self.fs.stream[node.offset..node.offset + node.size]
    }

    fn object(&self, index: usize) -> &[u8] {
        self.sf.object_data(self.cab(), &self.sf.objects[index])
    }

    fn text(&self, index: usize) -> Result<(String, &[u8]), String> {
        let mut reader = BinReader::new(self.object(index), !self.sf.little_endian);
        let name = reader.read_len_string_aligned()?;
        let size = reader.read_u32()? as usize;
        Ok((name, reader.read_bytes(size)?))
    }

    fn texts(&self) -> impl Iterator<Item = usize> + '_ {
        (0..self.sf.objects.len()).filter(|&index| index != self.entry)
    }

    fn check_fields(&self, index: usize, expected: &[(&str, &str)]) -> Result<(), String> {
        let ty = &self.sf.types[self.sf.objects[index].type_id];
        let fields = ty
            .nodes
            .first()
            .map(|root| root.children.as_slice())
            .unwrap_or_default();
        // Extra trailing fields would be missing from a newly written TextAsset.
        if fields.len() < expected.len()
            || (ty.class_id == 49 && fields.len() != expected.len())
            || fields
                .iter()
                .zip(expected)
                .any(|(field, &(name, shape))| field.name != name || type_shape(field) != shape)
        {
            return Err("游戏程序包的对象结构与已知格式不同".into());
        }
        Ok(())
    }
}

/// Type names, sizes and alignment (`!`) of a field, enough to tell that its bytes can be written by hand.
fn type_shape(node: &TypeNode) -> String {
    let mark = if node.align_after { "!" } else { "" };
    if node.children.is_empty() {
        return format!("{}{mark}:{}", node.type_name, node.byte_size);
    }
    let children: Vec<_> = node.children.iter().map(type_shape).collect();
    format!("{}{mark}{{{}}}", node.type_name, children.join(","))
}

fn push_counted(out: &mut Vec<u8>, bytes: &[u8]) -> Result<(), String> {
    let len = u32::try_from(bytes.len()).map_err(|_| "TextAsset 数据过大")?;
    out.extend_from_slice(&len.to_le_bytes());
    out.extend_from_slice(bytes);
    out.resize(out.len().next_multiple_of(4), 0);
    Ok(())
}

fn text_object(name: &str, content: &[u8]) -> Result<Vec<u8>, String> {
    let mut out = Vec::with_capacity(16 + name.len() + content.len());
    push_counted(&mut out, name.as_bytes())?;
    push_counted(&mut out, content)?;
    Ok(out)
}

/// Appends the plugin to `m_Container` with the preload range of the first item, as the released
/// packages do. The preload table stays as it is.
fn register_plugin(entry: &[u8]) -> HubResult<Vec<u8>> {
    let mut reader = BinReader::new(entry, false);
    let (count_at, count, first) = (|| {
        reader.read_len_string_aligned()?;
        let preload = reader.read_u32()? as usize;
        reader.read_bytes(preload.saturating_mul(12))?;
        let count_at = reader.pos;
        let count = reader.read_u32()?;
        let mut first = None;
        for _ in 0..count {
            let key = reader.read_len_string_aligned()?;
            let info = reader.read_bytes(20)?;
            if key.eq_ignore_ascii_case(PLUGIN_NAME) {
                return Ok((count_at, count, None));
            }
            first.get_or_insert(info);
        }
        Ok((count_at, count, Some(first.ok_or("游戏程序包的资源入口为空")?)))
    })()
    .map_err(|e: String| unsupported(e))?;
    let first = first.ok_or_else(|| already_modified("游戏程序包的资源入口里已有星枢插件"))?;
    if first[8..12] != [0; 4] {
        return Err(unsupported("游戏程序包的资源入口指向了其他文件"));
    }
    let mut out = Vec::with_capacity(entry.len() + 48);
    out.extend_from_slice(&entry[..reader.pos]);
    out[count_at..count_at + 4].copy_from_slice(&(count + 1).to_le_bytes());
    push_counted(&mut out, PLUGIN_NAME.as_bytes()).map_err(unsupported)?;
    out.extend_from_slice(&first[..12]);
    out.extend_from_slice(&PLUGIN_PATH_ID.to_le_bytes());
    out.extend_from_slice(&entry[reader.pos..]);
    Ok(out)
}

/// One row of the new object table. `start` only orders the data and is not written.
struct Slot<'a> {
    path_id: i64,
    type_id: usize,
    start: usize,
    data: &'a [u8],
}

fn rebuild_cab(source: &RuntimeBundle, slots: &[Slot<'_>]) -> Result<Vec<u8>, String> {
    let (raw, sf) = (source.cab(), &source.sf);
    let mut out = raw[..sf.object_table_offset].to_vec();
    out[sf.object_count_offset..sf.object_count_offset + 4]
        .copy_from_slice(&(slots.len() as u32).to_le_bytes());
    out.resize(sf.object_table_offset + slots.len() * OBJECT_ENTRY, 0);
    out.extend_from_slice(
        &raw[sf.object_table_offset + sf.objects.len() * OBJECT_ENTRY..sf.metadata_end],
    );
    let metadata = (out.len() - 48) as u32;
    let data = out.len().next_multiple_of(16);
    out.resize(data, 0);

    let align = if sf.objects.iter().all(|o| o.byte_start % 16 == 0) { 16 } else { 8 };
    // The data may be stored in another order than the table lists it. The sort is stable, so
    // the plugin, sharing its start with the row before it, lands right behind that row.
    let mut order: Vec<_> = (0..slots.len()).collect();
    order.sort_by_key(|&index| slots[index].start);
    for index in order {
        let slot = &slots[index];
        let start = data + (out.len() - data).next_multiple_of(align);
        out.resize(start, 0);
        let size = u32::try_from(slot.data.len()).map_err(|_| "TextAsset 数据过大")?;
        let row = &mut out[sf.object_table_offset + index * OBJECT_ENTRY..][..OBJECT_ENTRY];
        row[..8].copy_from_slice(&slot.path_id.to_le_bytes());
        row[8..16].copy_from_slice(&((start - data) as u64).to_le_bytes());
        row[16..20].copy_from_slice(&size.to_le_bytes());
        row[20..].copy_from_slice(&(slot.type_id as u32).to_le_bytes());
        out.extend_from_slice(slot.data);
    }
    let len = out.len() as u64;
    out[20..24].copy_from_slice(&metadata.to_be_bytes());
    out[24..32].copy_from_slice(&len.to_be_bytes());
    out[32..40].copy_from_slice(&(data as u64).to_be_bytes());
    Ok(out)
}

/// The written bundle must read back as exactly the planned objects.
fn verify(source: &RuntimeBundle, slots: &[Slot<'_>], bundle: &[u8]) -> Result<(), String> {
    let written = RuntimeBundle::load(bundle)?;
    if written.fs.nodes[0].path != source.fs.nodes[0].path
        || written.sf.engine != source.sf.engine
        || written.sf.types != source.sf.types
        || written.sf.objects.len() != slots.len()
        || slots.iter().enumerate().any(|(index, slot)| {
            let object = &written.sf.objects[index];
            object.path_id != slot.path_id
                || object.type_id != slot.type_id
                || written.object(index) != slot.data
        })
    {
        return Err("新的游戏程序包读回后与写入内容不符".into());
    }
    Ok(())
}

/// Every TextAsset in the bundle as name and content, in object table order.
pub(crate) fn runtime_text_assets(bundle: &[u8]) -> HubResult<Vec<(String, Vec<u8>)>> {
    let bundle = RuntimeBundle::load(bundle).map_err(unsupported)?;
    bundle
        .texts()
        .map(|index| bundle.text(index).map(|(name, content)| (name, content.to_vec())))
        .collect::<Result<_, _>>()
        .map_err(unsupported)
}

/// Replaces the game's program and adds the plugin; all other objects keep their bytes.
/// The result is not compressed.
pub(crate) fn build_runtime_bundle(
    vanilla: &[u8],
    game: &[u8],
    plugin: &[u8],
) -> HubResult<Vec<u8>> {
    let source = RuntimeBundle::load(vanilla).map_err(unsupported)?;
    let sf = &source.sf;
    if sf.version != 22 || !sf.little_endian || sf.platform != 19 {
        return Err(unsupported("游戏程序包不是已支持的电脑版格式"));
    }
    if sf.objects.iter().any(|o| o.path_id == PLUGIN_PATH_ID) {
        return Err(already_modified("游戏程序包里已有与星枢插件相同编号的对象"));
    }
    let mut target = None;
    for index in source.texts() {
        let (name, _) = source.text(index).map_err(unsupported)?;
        if name.eq_ignore_ascii_case(PLUGIN_NAME) {
            return Err(already_modified("游戏程序包里已有星枢插件"));
        }
        if name.eq_ignore_ascii_case(GAME_NAME) && target.replace((index, name)).is_some() {
            return Err(unsupported("游戏程序包里有多份游戏程序"));
        }
    }
    let (target, name) = target.ok_or_else(|| unsupported("游戏程序包里没有游戏程序"))?;
    source.check_fields(target, TEXT_FIELDS).map_err(unsupported)?;
    source.check_fields(source.entry, ENTRY_FIELDS).map_err(unsupported)?;

    let entry = register_plugin(source.object(source.entry))?;
    let game = text_object(&name, game).map_err(unsupported)?;
    let plugin = text_object(PLUGIN_NAME, plugin).map_err(unsupported)?;
    let mut slots: Vec<_> = sf
        .objects
        .iter()
        .enumerate()
        .map(|(index, object)| Slot {
            path_id: object.path_id,
            type_id: object.type_id,
            start: object.byte_start,
            data: if index == target {
                &game
            } else if index == source.entry {
                &entry
            } else {
                source.object(index)
            },
        })
        .collect();
    let at = slots
        .iter()
        .position(|slot| slot.path_id > PLUGIN_PATH_ID)
        .unwrap_or(slots.len());
    slots.insert(
        at,
        Slot {
            path_id: PLUGIN_PATH_ID,
            type_id: sf.objects[target].type_id,
            start: if at == 0 { 0 } else { slots[at - 1].start },
            data: &plugin,
        },
    );

    let cab = rebuild_cab(&source, &slots).map_err(unsupported)?;
    let bundle = pack_unityfs(&source.fs, 0, &cab).map_err(unsupported)?;
    drop(cab);
    verify(&source, &slots, &bundle).map_err(unsupported)?;
    Ok(bundle)
}

#[cfg(test)]
pub(crate) mod tests {
    use super::super::tests::{build_test_unityfs_bundle, make_text_asset_obj};
    use super::*;

    const ENTRY_ID: i64 = 1;

    // (depth, type, name, size, meta flags)
    type Field = (u8, &'static str, &'static str, i32, u32);

    fn string(depth: u8, name: &'static str) -> Vec<Field> {
        vec![
            (depth, "string", name, -1, 0),
            (depth + 1, "Array", "Array", -1, 0x4001),
            (depth + 2, "int", "size", 4, 0),
            (depth + 2, "char", "data", 1, 0),
        ]
    }

    fn asset_info(depth: u8, name: &'static str) -> Vec<Field> {
        vec![
            (depth, "AssetInfo", name, 20, 0),
            (depth + 1, "int", "preloadIndex", 4, 0),
            (depth + 1, "int", "preloadSize", 4, 0),
            (depth + 1, "PPtr<Object>", "asset", 12, 0),
            (depth + 2, "int", "m_FileID", 4, 0),
            (depth + 2, "SInt64", "m_PathID", 8, 0),
        ]
    }

    fn text_tree() -> Vec<Field> {
        [
            vec![(0, "TextAsset", "Base", -1, 0)],
            string(1, "m_Name"),
            string(1, "m_Script"),
        ]
        .concat()
    }

    fn entry_tree() -> Vec<Field> {
        [
            vec![(0, "AssetBundle", "Base", -1, 0)],
            string(1, "m_Name"),
            vec![
                (1, "vector", "m_PreloadTable", -1, 0),
                (2, "Array", "Array", -1, 0x4000),
                (3, "int", "size", 4, 0),
                (3, "PPtr<Object>", "data", 12, 0),
                (4, "int", "m_FileID", 4, 0),
                (4, "SInt64", "m_PathID", 8, 0),
                (1, "map", "m_Container", -1, 0),
                (2, "Array", "Array", -1, 0),
                (3, "int", "size", 4, 0),
                (3, "pair", "data", -1, 0),
            ],
            string(4, "first"),
            asset_info(4, "second"),
            asset_info(1, "m_MainAsset"),
            string(1, "m_AssetBundleName"),
            vec![(1, "bool", "m_IsStreamedSceneAssetBundle", 1, 0x4000)],
        ]
        .concat()
    }

    fn write_type(meta: &mut Vec<u8>, class: i32, fields: &[Field]) {
        meta.extend_from_slice(&class.to_le_bytes());
        meta.push(0);
        meta.extend_from_slice(&(-1i16).to_le_bytes());
        meta.extend_from_slice(&[8; 16]);
        let (mut nodes, mut strings) = (Vec::new(), Vec::new());
        for (index, &(depth, ty, name, size, flags)) in fields.iter().enumerate() {
            nodes.extend_from_slice(&[1, 0, depth, u8::from(ty == "Array")]);
            for text in [ty, name] {
                nodes.extend_from_slice(&(strings.len() as u32).to_le_bytes());
                strings.extend_from_slice(text.as_bytes());
                strings.push(0);
            }
            nodes.extend_from_slice(&size.to_le_bytes());
            nodes.extend_from_slice(&(index as u32).to_le_bytes());
            nodes.extend_from_slice(&flags.to_le_bytes());
            nodes.extend_from_slice(&[0; 8]);
        }
        meta.extend_from_slice(&(fields.len() as u32).to_le_bytes());
        meta.extend_from_slice(&(strings.len() as u32).to_le_bytes());
        meta.extend_from_slice(&nodes);
        meta.extend_from_slice(&strings);
        meta.extend_from_slice(&0u32.to_le_bytes());
    }

    fn entry_object(items: &[(&str, i64)]) -> Vec<u8> {
        let mut out = Vec::new();
        push_counted(&mut out, b"group.bundle").unwrap();
        out.extend_from_slice(&(items.len() as u32).to_le_bytes());
        for &(_, id) in items {
            out.extend_from_slice(&0i32.to_le_bytes());
            out.extend_from_slice(&id.to_le_bytes());
        }
        out.extend_from_slice(&(items.len() as u32).to_le_bytes());
        // Preload positions deliberately differ from the container order.
        for (index, &(key, id)) in items.iter().enumerate() {
            push_counted(&mut out, key.as_bytes()).unwrap();
            out.extend_from_slice(&((items.len() - 1 - index) as i32).to_le_bytes());
            out.extend_from_slice(&1i32.to_le_bytes());
            out.extend_from_slice(&0i32.to_le_bytes());
            out.extend_from_slice(&id.to_le_bytes());
        }
        out.extend_from_slice(&[0; 20]);
        push_counted(&mut out, b"group.bundle").unwrap();
        out.extend_from_slice(&[0; 4]);
        out
    }

    /// `objects` in table order as (path id, is the entry, bytes); `stored` is the order of their data.
    fn pack(
        types: [&[Field]; 2],
        objects: &[(i64, bool, Vec<u8>)],
        stored: &[usize],
        align: usize,
    ) -> Vec<u8> {
        let mut data = Vec::new();
        let mut starts = vec![0; objects.len()];
        for &index in stored {
            data.resize(data.len().next_multiple_of(align), 0);
            starts[index] = data.len();
            data.extend_from_slice(&objects[index].2);
        }
        let mut meta = b"2022.3.62f3\0".to_vec();
        meta.extend_from_slice(&19u32.to_le_bytes());
        meta.push(1);
        meta.extend_from_slice(&2u32.to_le_bytes());
        write_type(&mut meta, 49, types[0]);
        write_type(&mut meta, 142, types[1]);
        meta.extend_from_slice(&(objects.len() as u32).to_le_bytes());
        meta.resize(meta.len().next_multiple_of(4), 0);
        for (index, (id, entry, bytes)) in objects.iter().enumerate() {
            meta.extend_from_slice(&id.to_le_bytes());
            meta.extend_from_slice(&(starts[index] as u64).to_le_bytes());
            meta.extend_from_slice(&(bytes.len() as u32).to_le_bytes());
            meta.extend_from_slice(&u32::from(*entry).to_le_bytes());
        }
        meta.extend_from_slice(&[0; 13]);
        let offset = (48 + meta.len()).next_multiple_of(16);
        let mut cab = vec![0; 48];
        cab[8..12].copy_from_slice(&22u32.to_be_bytes());
        cab[20..24].copy_from_slice(&(meta.len() as u32).to_be_bytes());
        cab[24..32].copy_from_slice(&((offset + data.len()) as u64).to_be_bytes());
        cab[32..40].copy_from_slice(&(offset as u64).to_be_bytes());
        cab.extend_from_slice(&meta);
        cab.resize(offset, 0);
        cab.extend_from_slice(&data);
        let fs = UnityFsParsed {
            format_ver: 8,
            player_ver: "5.x.x".into(),
            engine_ver: "2022.3.62f3".into(),
            stream: Vec::new(),
            nodes: vec![FsNode {
                offset: 0,
                size: 0,
                nflags: 4,
                path: "CAB-runtime".into(),
            }],
        };
        pack_unityfs(&fs, 0, &cab).unwrap()
    }

    fn objects(texts: &[(i64, &str, &[u8])]) -> Vec<(i64, bool, Vec<u8>)> {
        let items: Vec<_> = texts.iter().map(|&(id, name, _)| (name, id)).collect();
        let mut objects: Vec<_> = texts
            .iter()
            .map(|&(id, name, bytes)| (id, false, make_text_asset_obj(name, bytes)))
            .collect();
        objects.push((ENTRY_ID, true, entry_object(&items)));
        objects.sort_by_key(|o| o.0);
        objects
    }

    /// A program bundle laid out like the game's own, for the other modules' tests.
    pub(crate) fn runtime_fixture(texts: &[(i64, &str, &[u8])]) -> Vec<u8> {
        let objects = objects(texts);
        let stored: Vec<_> = (0..objects.len()).collect();
        pack([&text_tree(), &entry_tree()], &objects, &stored, 8)
    }

    const TEXTS: &[(i64, &str, &[u8])] = &[
        (-70, "mscorlib.dll", b"core"),
        (-5, GAME_NAME, b"game program"),
        (40, "UniTask.dll", b"task!"),
        (100_000_000, "System.dll", b"sys"),
    ];

    fn table(bundle: &RuntimeBundle) -> Vec<i64> {
        bundle.sf.objects.iter().map(|o| o.path_id).collect()
    }

    fn stored_order(bundle: &RuntimeBundle) -> Vec<i64> {
        let mut objects: Vec<_> = bundle.sf.objects.iter().collect();
        objects.sort_by_key(|o| o.byte_start);
        objects.iter().map(|o| o.path_id).collect()
    }

    /// Container items as (key, preload index, preload size, file, path) and the raw preload table.
    fn entry_items(bundle: &RuntimeBundle) -> (Vec<(String, u32, u32, u32, i64)>, Vec<u8>) {
        let mut r = BinReader::new(bundle.object(bundle.entry), false);
        r.read_len_string_aligned().unwrap();
        let count = r.read_u32().unwrap() as usize;
        let preload = r.read_bytes(count * 12).unwrap().to_vec();
        let items = (0..r.read_u32().unwrap())
            .map(|_| {
                (
                    r.read_len_string_aligned().unwrap(),
                    r.read_u32().unwrap(),
                    r.read_u32().unwrap(),
                    r.read_u32().unwrap(),
                    r.read_i64().unwrap(),
                )
            })
            .collect();
        (items, preload)
    }

    fn check_built(vanilla: &[u8], built: &[u8], game: &[u8], plugin: &[u8]) {
        let (old, new) = (RuntimeBundle::load(vanilla).unwrap(), RuntimeBundle::load(built).unwrap());
        assert_eq!(new.sf.objects.len(), old.sf.objects.len() + 1);
        for (index, object) in new.sf.objects.iter().enumerate() {
            if index == new.entry {
                continue;
            }
            let (name, content) = new.text(index).unwrap();
            if object.path_id == PLUGIN_PATH_ID {
                assert_eq!((name.as_str(), content), (PLUGIN_NAME, plugin));
                continue;
            }
            let before = old.sf.objects.iter().position(|o| o.path_id == object.path_id).unwrap();
            if name == GAME_NAME {
                assert_eq!(content, game);
            } else {
                assert_eq!(new.object(index), old.object(before));
            }
        }
        let ((mut items, preload), (old_items, old_preload)) = (entry_items(&new), entry_items(&old));
        let (_, index, size, file, _) = old_items[0].clone();
        assert_eq!(items.pop().unwrap(), (PLUGIN_NAME.into(), index, size, file, PLUGIN_PATH_ID));
        assert_eq!((items, preload), (old_items, old_preload));
    }

    fn code(result: HubResult<Vec<u8>>) -> String {
        result.unwrap_err().code
    }

    #[test]
    fn rebuilds_the_runtime_bundle_with_the_plugin() {
        let vanilla = runtime_fixture(TEXTS);
        let names: Vec<_> = runtime_text_assets(&vanilla).unwrap();
        assert_eq!(names.len(), 4);
        assert_eq!(names[1], (GAME_NAME.to_string(), b"game program".to_vec()));

        for (game, plugin) in [(&b"longer game program"[..], &b"plugin"[..]), (b"g", b"p")] {
            let built = build_runtime_bundle(&vanilla, game, plugin).unwrap();
            check_built(&vanilla, &built, game, plugin);
            let bundle = RuntimeBundle::load(&built).unwrap();
            let ids = [-70, -5, ENTRY_ID, 40, PLUGIN_PATH_ID, 100_000_000];
            assert_eq!(table(&bundle), ids);
            assert_eq!(stored_order(&bundle), ids);
            assert!(bundle.sf.objects.iter().all(|o| o.byte_start % 8 == 0));
        }
    }

    #[test]
    fn keeps_unsorted_tables_and_data_order() {
        let mut list = objects(TEXTS);
        list.swap(0, 3);
        // Table: 40, -5, 1, -70, 100000000. Data: last row first.
        for align in [8, 16] {
            let vanilla = pack([&text_tree(), &entry_tree()], &list, &[4, 2, 0, 3, 1], align);
            let built = build_runtime_bundle(&vanilla, b"new", b"plugin").unwrap();
            check_built(&vanilla, &built, b"new", b"plugin");
            let bundle = RuntimeBundle::load(&built).unwrap();
            assert_eq!(table(&bundle), [40, -5, 1, -70, PLUGIN_PATH_ID, 100_000_000]);
            assert_eq!(stored_order(&bundle), [100_000_000, 1, 40, -70, PLUGIN_PATH_ID, -5]);
            assert!(bundle.sf.objects.iter().all(|o| o.byte_start % align == 0));
        }
    }

    #[test]
    fn follows_the_number_of_objects_in_the_bundle() {
        let more = [TEXTS, &[(-900, "New.Module.dll", b"added"), (7, "Other.dll", b"")]].concat();
        for texts in [&TEXTS[1..2], &TEXTS[..3], &more, &[(200_000_000, GAME_NAME, b"game")]] {
            let vanilla = runtime_fixture(texts);
            let built = build_runtime_bundle(&vanilla, b"new", b"plugin").unwrap();
            check_built(&vanilla, &built, b"new", b"plugin");
            assert_eq!(runtime_text_assets(&built).unwrap().len(), texts.len() + 1);
        }
        // The plugin's number may also be the lowest one.
        let list = vec![
            (200_000_000, false, make_text_asset_obj(GAME_NAME, b"game")),
            (300_000_000, true, entry_object(&[("e", 200_000_000)])),
        ];
        let vanilla = pack([&text_tree(), &entry_tree()], &list, &[0, 1], 8);
        let built = build_runtime_bundle(&vanilla, b"new", b"plugin").unwrap();
        check_built(&vanilla, &built, b"new", b"plugin");
        let ids = [PLUGIN_PATH_ID, 200_000_000, 300_000_000];
        assert_eq!(stored_order(&RuntimeBundle::load(&built).unwrap()), ids);
    }

    #[test]
    fn refuses_bundles_that_already_carry_a_plugin() {
        let game = TEXTS[1];
        let taken = runtime_fixture(&[game, (PLUGIN_PATH_ID, "Other.dll", b"x")]);
        assert_eq!(code(build_runtime_bundle(&taken, b"g", b"p")), "RUNTIME_BUNDLE_MODIFIED");
        let named = runtime_fixture(&[game, (5, "xingshu.runtime.dll", b"x")]);
        assert_eq!(code(build_runtime_bundle(&named, b"g", b"p")), "RUNTIME_BUNDLE_MODIFIED");
        let list = vec![
            (-5, false, make_text_asset_obj(GAME_NAME, b"game")),
            (ENTRY_ID, true, entry_object(&[("e", -5), (PLUGIN_NAME, -5)])),
        ];
        let listed = pack([&text_tree(), &entry_tree()], &list, &[0, 1], 8);
        assert_eq!(code(build_runtime_bundle(&listed, b"g", b"p")), "RUNTIME_BUNDLE_MODIFIED");

        let built = build_runtime_bundle(&runtime_fixture(TEXTS), b"g", b"p").unwrap();
        assert_eq!(code(build_runtime_bundle(&built, b"g", b"p")), "RUNTIME_BUNDLE_MODIFIED");
    }

    #[test]
    fn refuses_unknown_or_broken_bundles() {
        let refused = |bundle: &[u8], reason: &str| {
            let error = build_runtime_bundle(bundle, b"g", b"p").unwrap_err();
            assert_eq!(error.code, "RUNTIME_BUNDLE_UNSUPPORTED");
            assert!(error.message.contains(reason), "{reason}: {}", error.message);
        };
        let trees: [&[Field]; 2] = [&text_tree(), &entry_tree()];
        let good = objects(TEXTS);
        let stored = [0, 1, 2, 3, 4];
        let vanilla = pack(trees, &good, &stored, 8);

        refused(b"", "不是有效的 UnityFS");
        refused(b"UnityFS\0", "越界");
        refused(&vanilla[..vanilla.len() - 1], "长度与声明不符");
        // No game program, and two of them.
        refused(&runtime_fixture(&TEXTS[2..]), "没有游戏程序");
        refused(&runtime_fixture(&[TEXTS[1], (9, GAME_NAME, b"again")]), "多份游戏程序");

        // No entry, two entries, an empty one, one pointing at an object that is not there.
        refused(&pack(trees, &good[..2], &[0, 1], 8), "缺少资源入口");
        let mut list = good.clone();
        list.push((2, true, entry_object(&[("e", -5)])));
        refused(&pack(trees, &list, &[0, 1, 2, 3, 4, 5], 8), "未支持的对象");
        for (items, reason) in [(&[][..], "资源入口为空"), (&[("e", 12345)], "引用无效")] {
            let mut list = good.clone();
            list[2].2 = entry_object(items);
            refused(&pack(trees, &list, &stored, 8), reason);
        }
        // Data that runs past the declared fields.
        let mut list = good.clone();
        list[0].2.extend_from_slice(&[0; 4]);
        refused(&pack(trees, &list, &stored, 8), "未解析数据");

        // Changed object layouts, and a type table without layouts.
        let extra = [text_tree(), string(1, "m_PathName")].concat();
        let mut list = good.clone();
        for (_, entry, bytes) in &mut list {
            if !*entry {
                bytes.extend_from_slice(&[0; 4]);
            }
        }
        refused(&pack([&extra, &entry_tree()], &list, &stored, 8), "长度异常");
        let mut renamed = entry_tree();
        renamed.iter_mut().find(|f| f.2 == "m_Container").unwrap().2 = "m_Assets";
        refused(&pack([&text_tree(), &renamed], &good, &stored, 8), "结构与已知格式不同");
        let plain = |class| {
            build_test_unityfs_bundle(
                "CAB-runtime",
                vec![(49, 0), (class, 0)],
                vec![
                    (-5, 0, make_text_asset_obj(GAME_NAME, b"game")),
                    (ENTRY_ID, 1, entry_object(&[("e", -5)])),
                ],
            )
        };
        assert_eq!(runtime_text_assets(&plain(142)).unwrap().len(), 1);
        refused(&plain(142), "结构与已知格式不同");
        // Neither a TextAsset nor an AssetBundle.
        assert!(runtime_text_assets(&plain(150)).is_err());
        refused(&plain(150), "未支持的对象");
    }

    /// The same bundle with its stream in one block of the given compression type.
    fn recompress(bundle: &[u8], kind: u16) -> Vec<u8> {
        let fs = parse_unityfs(bundle, false).unwrap();
        let block = |raw: &[u8]| match kind {
            1 => {
                let mut out = Vec::new();
                let options = lzma_rs::compress::Options {
                    unpacked_size: lzma_rs::compress::UnpackedSize::SkipWritingToHeader,
                };
                lzma_rs::lzma_compress_with_options(&mut &raw[..], &mut out, &options).unwrap();
                out
            }
            2 | 3 => {
                // Literals only.
                let mut out = vec![0xf0];
                let mut rest = raw.len() - 15;
                while rest >= 255 {
                    out.push(255);
                    rest -= 255;
                }
                out.push(rest as u8);
                out.extend_from_slice(raw);
                out
            }
            _ => raw.to_vec(),
        };
        let stream = block(&fs.stream);
        let mut info = vec![0; 16];
        info.extend_from_slice(&1u32.to_be_bytes());
        info.extend_from_slice(&(fs.stream.len() as u32).to_be_bytes());
        info.extend_from_slice(&(stream.len() as u32).to_be_bytes());
        info.extend_from_slice(&kind.to_be_bytes());
        info.extend_from_slice(&1u32.to_be_bytes());
        info.extend_from_slice(&0u64.to_be_bytes());
        info.extend_from_slice(&(fs.stream.len() as u64).to_be_bytes());
        info.extend_from_slice(&4u32.to_be_bytes());
        info.extend_from_slice(b"CAB-runtime\0");
        let packed = block(&info);
        let mut out = b"UnityFS\0\0\0\0\x085.x.x\x002022.3.62f3\0".to_vec();
        let size_at = out.len();
        out.extend_from_slice(&[0; 8]);
        out.extend_from_slice(&(packed.len() as u32).to_be_bytes());
        out.extend_from_slice(&(info.len() as u32).to_be_bytes());
        // The index follows the data, as in the released packages.
        out.extend_from_slice(&(0xc0 | u32::from(kind)).to_be_bytes());
        out.resize(out.len().next_multiple_of(16), 0);
        out.extend_from_slice(&stream);
        out.extend_from_slice(&packed);
        let len = out.len() as u64;
        out[size_at..size_at + 8].copy_from_slice(&len.to_be_bytes());
        out
    }

    #[test]
    fn reads_every_unityfs_compression() {
        let vanilla = runtime_fixture(TEXTS);
        let expected = runtime_text_assets(&vanilla).unwrap();
        let built = build_runtime_bundle(&vanilla, b"new", b"plugin").unwrap();
        for kind in 0..=3 {
            let bundle = recompress(&vanilla, kind);
            assert_eq!(runtime_text_assets(&bundle).unwrap(), expected, "type {kind}");
            assert_eq!(build_runtime_bundle(&bundle, b"new", b"plugin").unwrap(), built);
        }
        assert!(runtime_text_assets(&recompress(&vanilla, 4)).is_err());
    }

    /// `XINGSHU_TEST_RUNTIME_BUNDLES`: official and released bundles, separated by semicolons.
    /// The programs of each released bundle are moved onto every official one.
    /// `XINGSHU_TEST_RUNTIME_OUT`: optional folder for the results.
    #[test]
    fn rebuilds_real_runtime_bundles_from_env() {
        let Ok(paths) = std::env::var("XINGSHU_TEST_RUNTIME_BUNDLES") else {
            return;
        };
        let out = std::env::var_os("XINGSHU_TEST_RUNTIME_OUT").map(PathBuf::from);
        let find = |texts: &[(String, Vec<u8>)], name: &str| {
            texts.iter().find(|(n, _)| n == name).map(|(_, bytes)| bytes.clone())
        };
        let (mut official, mut released) = (Vec::new(), Vec::new());
        for path in paths.split(';').filter(|p| !p.is_empty()) {
            let raw = fs::read(path).unwrap();
            let started = std::time::Instant::now();
            let texts = runtime_text_assets(&raw).unwrap();
            println!("read {path}: {} programs, {:?}", texts.len(), started.elapsed());
            let game = find(&texts, GAME_NAME).unwrap();
            match find(&texts, PLUGIN_NAME) {
                Some(plugin) => {
                    assert_eq!(code(build_runtime_bundle(&raw, &game, &plugin)), "RUNTIME_BUNDLE_MODIFIED");
                    released.push((game, plugin));
                }
                None => official.push((raw, game)),
            }
        }
        assert!(!official.is_empty());
        for (index, (raw, own)) in official.iter().enumerate() {
            let own = [(own.clone(), b"plugin".to_vec())];
            let programs = if released.is_empty() { &own[..] } else { &released[..] };
            for (from, (game, plugin)) in programs.iter().enumerate() {
                let started = std::time::Instant::now();
                let built = build_runtime_bundle(raw, game, plugin).unwrap();
                println!("official {index} + released {from}: {} bytes, {:?}", built.len(), started.elapsed());
                check_built(raw, &built, game, plugin);
                if let Some(out) = &out {
                    fs::write(out.join(format!("{index}-{from}.bundle")), &built).unwrap();
                }
            }
        }
    }
}
