"""Local-only fixture API for ExamineBrowserTests. No production data or credentials.
Run: python CnGalWebSite/CnGalWebSite.UnitTest/Fixtures/examine_api.py
"""
import json
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlparse

PORT = 5361
MEDIA = f"http://127.0.0.1:{PORT}/fixture-image.svg"
STATE = {}
COUNTS = {}
SECTION_WRITES = []
REVIEW_TAGS = [{"id": index, "name": name} for index, name in enumerate(
    ["视觉小说（VNG）", "女性", "同班同学（同级生）", "电波", "天然呆", "蠢萌", "红颜知己"], 1)]
EDIT_PARTS = dict(main="EstablishMain", addInfor="EstablishAddInfor", mainPage="EstablishMainPage",
                  images="EstablishImages", relevances="EstablishRelevances", tags="EstablishTags",
                  audio="EstablishAudio", website="EstablishWebsite")


def edit_form(query):
    record_id = int(query.get("reeditid", 0))
    locks = set(EDIT_PARTS) if record_id == 1005 else {"images"}
    result = {"mode": "Existing", "sections": [
        {"operation": op, "revision": "v1",
         "state": "Locked" if name in locks else "Preview" if name == "main" else "Normal"}
        for name, op in EDIT_PARTS.items()
    ]}
    if query.get("statesonly") == "true":
        return result
    data = {name: {"id": 42} for name in EDIT_PARTS}
    data.update(id=42, name="待审稿", type=0)
    data["main"].update(name="正式稿" if "main" in locks else "待审稿", displayName="游戏")
    data["images"]["images"] = [{"image": MEDIA, "note": "正式相册"}]
    data["mainPage"]["context"] = "正式正文"
    if record_id == 1007:
        result.update(mode="ResumeCreation", groupRevision="game-1007",
                      linkedRoles=[dict(id=43, mainRecordId=1008, rejected=True)])
    if record_id == 1006:
        data["tags"]["tags"] = [{"displayName": "短发"}]
    result["data"] = data
    if record_id:
        result["recovery"] = {
            "recordId": record_id, "comments": "检查标题 <b>原文</b>", "note": "上次说明",
            "targets": ["EstablishMain"], "parts": {} if "main" in locks else {
                "establishMain": {"id": 42, "name": "驳回稿", "displayName": "游戏"}}
        }
    if record_id == 1007:
        result["recovery"]["mainRecordId"] = record_id
    return result



def legacy_content(new=False):
    body = ("<h2>故事与角色</h2><p>"
            + ("补充后的故事介绍。" if new else "原有的故事介绍。") * 8
            + "</p><table><tr><th>项目</th><th>说明</th></tr><tr><td>世界观</td><td>一段新的旅程</td></tr></table>")
    name = "夏日回响 · 特别篇" if new else "夏日回响"
    intro = (("修改后的文本内容。\n" if new else "这是一条多行的简介。\n") * 12)
    return {
        "mainPage": body,
        "texts": [{
            "modifier": "主要信息",
            "informations": [
                {"displayName": "名称", "displayValue": name},
                {"displayName": "简介", "displayValue": intro},
                {"displayName": "别称", "displayValue": "Echoes"},
            ],
        }],
        "pictures": [{"note": "主视觉 · 2026", "url": MEDIA, "priority": 1}],
        "relevances": [
            {"entry": {"id": 42, "name": "关联作品"}},
            {"tag": {"id": 3, "name": "视觉小说"}},
        ],
        "outlinks": [{
            "displayName": "官方网站",
            "displayValue": "https://example.com/" + "long-path/" * 14,
            "link": "https://example.com/" + "long-path/" * 14,
        }],
        "audio": [{
            "name": "主题曲试听",
            "url": f"http://127.0.0.1:{PORT}/fixture-audio.mp3",
            "briefIntroduction": "主题曲试听片段",
            "thumbnail": MEDIA,
            "priority": 1,
            "duration": "00:03:00",
        }],
    }


def empty_model():
    return {
        "mainPage": "",
        "texts": [],
        "pictures": [],
        "relevances": [],
        "outlinks": [],
        "audio": [],
    }


def record(record_id):
    raw_after = ("补充游戏简介与关联资料，更新主视觉。\n"
                 "补充后的介绍 未修改的内容\n"
                 "# Markdown 标题 **加粗** [链接](https://example.com/)\n"
                 f"<img src='{MEDIA}?raw-source'><iframe src='{MEDIA}?raw-frame'></iframe><br>\n"
                 "<del>作者原有删除线</del><ins class='diffmod'>作者原有下划线</ins> &amp;\n"
                 "![主视觉](https://example.com/" + "long-source-path/" * 20 + "image.png)")
    result = {
        "id": record_id,
        "objectId": 42,
        "objectName": "夏日回响 · 特别篇",
        "objectBriefIntroduction": "一部关于相遇、成长与夏天的视觉小说。",
        "image": MEDIA,
        "type": 0,
        "operation": 2,
        "userId": "editor-test",
        "userName": "星海编辑",
        "applyTime": "2026-11-12T09:30:00",
        "isAdmin": True,
        "isPassed": None if record_id >= 100 else True,
        "beforeModel": legacy_content(),
        "afterModel": legacy_content(True),
        "rawContent": raw_after,
        "rawBeforeContent": raw_after.replace("补充后的介绍", "原有介绍"),
        "editOverview": ("补充游戏简介与关联资料，更新主视觉。<br>"
                         "<del>原有介绍</del> <ins>补充后的介绍</ins> 未修改的内容<br>"
                         "# Markdown 标题 **加粗** [链接](https://example.com/)<br>"
                         f"<img src='{MEDIA}?raw-source'><iframe src='{MEDIA}?raw-frame'></iframe><br>"
                         "![主视觉](https://example.com/" + "long-source-path/" * 20 + "image.png)"),
        "comments": "",
        "note": "资料来源：官方发布信息。\n补充内容已核对。",
        "sensitiveWords": [],
        "contributionValue": 2,
        "submissionOnly": False,
    }
    if record_id in (102, 103):
        result.update(
            isPassed=record_id == 102,
            comments="资料已核对。" if record_id == 102 else "请补充可核验的来源。",
            passedAdminName="审核员",
            passedTime="2026-11-12T10:15:00",
        )
    if record_id in (901, 916, 917):
        result.update(
            isPassed=True,
            comments="资料已核对。",
            passedAdminName="审核员",
            passedTime="2026-11-12T10:15:00",
        )
    if record_id == 104:
        result["prepositionExamineId"] = 101
    if record_id == 105:
        result["isAdmin"] = False
    if record_id == 106:
        result.update(
            type=4,
            operation=12,
            submissionOnly=True,
            beforeModel=empty_model(),
            afterModel={
                "mainPage": "<p>这是一条单份评论内容。</p>",
                "texts": [],
                "pictures": [],
                "relevances": [],
                "outlinks": [],
                "audio": [],
            },
        )
    if record_id == 110:
        result.update(
            image=f"http://127.0.0.1:{PORT}/missing.png",
            beforeModel=empty_model(),
            afterModel={
                "mainPage": "",
                "texts": [],
                "pictures": [{"note": "失效图片", "url": f"http://127.0.0.1:{PORT}/missing.png", "priority": 1}],
                "relevances": [],
                "outlinks": [],
                "audio": [],
            },
        )
    if record_id == 112:
        before, after = result["beforeModel"], result["afterModel"]
        before["texts"][0]["informations"].append({"displayName": "旧别名", "displayValue": "Summer"})
        after["texts"][0]["informations"].append({"displayName": "发行日期", "displayValue": "2026 年 12 月 15 日"})
        after["pictures"][0].update(note="夏日主视觉", priority=3)
        after["audio"][0].update(name="片尾曲试听", briefIntroduction="更新后的试听片段")
        after["outlinks"][0].update(displayValue="官方网站", link="https://example.com/new")
        after["relevances"].append({"tag": {"id": 123, "name": "校园"}})
        before["mainPage"] += '<p><a href="/old">详情</a></p>'
        after["mainPage"] += '<p><a href="/new">详情</a></p>'
        result["rawContent"] = "新标题\r\n原文 &amp; <strong>示例</strong>\n新结尾"
        result["rawBeforeContent"] = result["rawContent"].replace("新", "旧")
    if record_id == 113:
        result.update(isPassed=True)
    if record_id in (114, 115):
        result["beforeModel"] = empty_model()
        fields = [("唯一名称", "111111"), ("显示名称", "星海"), ("简介", "第一行\n第二行")]
        result["afterModel"] = empty_model()
        result["afterModel"]["texts"] = [{"modifier": "主要信息", "informations": [
            {"displayName": key, "displayValue": value} for key, value in fields]}]
        result["rawContent"] = json.dumps({"Items": [
            {"Key": key, "Value": value} for key, (_, value) in zip(
                ("Name", "DisplayName", "BriefIntroduction"), fields)
        ]}, ensure_ascii=False, separators=(",", ":"))
        result["rawBeforeContent"] = None if record_id == 114 else result["rawContent"].replace("星海", "星空")
    if record_id == 111:
        result.update(beforeModel=empty_model(), afterModel=empty_model(), editOverview="", note="", comments="")
    if record_id in (118, 119, 120):
        text = "终于通关了，很喜欢结局。"
        result.update(type=7, operation=23, objectId=9001, objectName="夏日回响", playedGameEntryId=42,
                      isPassed=True, passedAdminName="审核员", passedTime="2026-11-12T10:15:00",
                      note="", contributionValue=0, beforeModel=empty_model(), afterModel=empty_model(),
                      rawBeforeContent=None, editOverview="",
                      rawContent=json.dumps({"PlayImpressions": text, "ShowPublicly": True}, ensure_ascii=False))
        def impressions(text):
            return [{"modifier": "游玩记录", "informations": [
                {"displayName": "游玩感想", "displayValue": text}, {"displayName": "是否公开", "displayValue": "是"}]}]
        result["afterModel"]["texts"] = impressions(text)
        if record_id == 119:
            result["beforeModel"]["texts"] = impressions("还没通关。")
        if record_id == 120:
            result.update(objectName=None, playedGameEntryId=None)
            result["afterModel"]["relevances"] = [{"entry": {"id": 42, "name": "夏日回响"}}]
            result["afterModel"]["texts"][0]["informations"].append({"displayName": "游戏", "displayValue": "夏日回响"})
            result["beforeModel"] = result["afterModel"]
    if record_id in (116, 917):
        result.update(operation=7, beforeModel=empty_model(), afterModel=empty_model())
        result["afterModel"]["relevances"] = [{"tag": tag} for tag in REVIEW_TAGS]
        if record_id == 116:
            result["beforeModel"]["relevances"] = [{"tag": {"id": 10, "name": "旧标签"}}]
    if record_id in STATE:
        result.update(STATE[record_id])
    return result


def overview(record_id):
    ids = [] if record_id == 900 else [record_id] if record_id in (901, 916) else list(range(10, 31)) + ([record_id] if record_id in (102, 113, 917) else [])
    return {
        "objectId": 42,
        "objectName": "夏日回响 · 特别篇",
        "type": 0,
        "objectBriefIntroduction": "一部关于相遇、成长与夏天的视觉小说。",
        "image": MEDIA,
        "examines": [
            {
                "id": i,
                "userId": "editor-test",
                "userName": "星海编辑",
                "operation": 5 if i % 3 == 0 else 2,
                "applyTime": "2026-11-12T09:30:00",
                "passedTime": "2026-11-12T10:15:00",
                "passedAdminName": "审核员",
                "editOverview": f"<p>第 {i} 次修改：补充说明与图片。</p>",
                "note": "资料来源已核对。",
            }
            for i in ids
        ],
    }


def entry_model(version):
    return {
        "mainPage": f"<h2>版本 #{version}</h2><p>历史还原内容，与当前审核详情独立。</p>",
        "name": "夏日回响",
        "briefIntroduction": f"截至记录 #{version} 的简介。",
        "mainPicture": MEDIA,
        "information": [{"name": "别称", "value": "Echoes"}],
    }


def caption_body():
    # Match the existing Markdown renderer's image + strong output, including
    # captions inside linked images, plus semantic figure markup.
    image = f'<img src="{MEDIA}" alt="主视觉">'
    return (
        f'<p>{image}<strong id="caption-plain">普通图片说明</strong></p>'
        f'<p><a id="caption-link" href="https://example.com/game">{image}'
        '<strong id="caption-linked">带外链图片说明</strong></a></p>'
        f'<p><a href="https://example.com/game">{image}</a>'
        '<strong id="caption-outside">链接外的图片说明</strong></p>'
        f'<figure>{image}<figcaption id="caption-semantic">'
        '<strong><a href="https://example.com/source">图片来源说明</a></strong></figcaption></figure>'
        f'<p>{image}<strong id="caption-long">' + 'long-caption-without-spaces-' * 15
        + f'</strong><br>{image}<strong id="caption-next">连续图片说明</strong></p>'
        f'<p>{image}</p><p><strong id="ordinary-bold">普通正文加粗</strong> '
        '<a id="ordinary-link" href="https://example.com">普通正文链接</a></p>'
    )


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *_):
        pass

    def send(self, data, status=200, content_type="application/json"):
        raw = data.encode("utf-8") if isinstance(data, str) else json.dumps(data, ensure_ascii=False).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", content_type + "; charset=utf-8")
        self.send_header("Access-Control-Allow-Origin", "*")
        self.end_headers()
        try:
            self.wfile.write(raw)
        except (BrokenPipeError, ConnectionResetError, ConnectionAbortedError):
            pass

    def do_GET(self):
        path = urlparse(self.path).path.lower()
        if path == "/__section_writes":
            return self.send(SECTION_WRITES)
        if path == "/api/entries/getallentries/1":
            return self.send(["共享角色"])
        if path.startswith("/api/entries/getid/"):
            return self.send(43)
        if path == "/api/entries/geteditform/43":
            form = edit_form({})
            data = form["data"]
            data.update(id=43, type=1, name="共享角色")
            for part in EDIT_PARTS:
                data[part].update(id=43, type=1)
            data["main"].update(name="共享角色", displayName="共享角色")
            if "reeditid=1008" in self.path.lower():
                form.update(mode="ResumeCreation", groupRevision="role-1008", recovery=dict(
                    recordId=1008, mainRecordId=1008, targets=["EstablishMain"], parts=dict(establishMain=data["main"])))
            form["relatedGames"] = [{"id": 44, "name": "旧作"}]
            return self.send(form)
        if path == "/api/entries/geteditform/42":
            return self.send(edit_form({k.lower(): v[0] for k, v in parse_qs(urlparse(self.path).query).items()}))
        if path == "/api/tags/gettagstreeview":
            return self.send([
                {"id": 1, "title": "游戏", "children": [
                    {"id": 11, "title": "题材", "children": [{"id": 12, "title": "校园题材"}]}]},
                {"id": 2, "title": "角色", "children": [{"id": 21, "title": "短发"}]},
                {"id": 3, "title": "STAFF", "children": [{"id": 31, "title": "原画师"}]},
                {"id": 4, "title": "制作组", "children": [{"id": 41, "title": "同人社团"}]},
            ])
        if path == "/__fixture":
            return self.send({"fixture": "cngal-examine-local"})
        if path == "/fixture-image.svg":
            size = {"portrait": (600, 1200), "small": (96, 96), "wide": (1600, 400)}.get(urlparse(self.path).query)
            dimensions = f'width="{size[0]}" height="{size[1]}" preserveAspectRatio="xMidYMid slice"' if size else ""
            svg = (f'<svg xmlns="http://www.w3.org/2000/svg" {dimensions} viewBox="0 0 460 215">'
                   '<rect width="460" height="215" fill="#dce8f8"/>'
                   '<circle cx="365" cy="65" r="36" fill="#fff4cf"/>'
                   '<path d="M0 175L140 70L255 170L340 120L460 200V215H0Z" fill="#789bb9"/>'
                   '<text x="24" y="195" fill="white" font-size="26">Echoes of Summer</text></svg>')
            return self.send(svg, content_type="image/svg+xml")
        if "missing" in path or "fixture-audio" in path:
            return self.send({}, 404)
        if path == "/api/space/getuserview/editor-test":
            return self.send({
                "id": "editor-test", "userCertification": None,
                "basicInfor": {"id": "editor-test", "name": "星海编辑", "photoPath": MEDIA},
            })
        if path == "/api/space/getusereditrecord":
            query = {key.lower(): value[0] for key, value in parse_qs(urlparse(self.path).query).items()}
            if query.get("userid") != "editor-test":
                return self.send({}, 404)
            statuses = {"Passed": True, "Passing": None, "UnPassed": False}
            status = query.get("screeningconditions")
            result = []
            for record_id in range(1, 15):
                passed = [None, True, False][record_id % 3]
                if status in statuses and passed is not statuses[status]:
                    continue
                result.append({
                    "id": record_id, "type": 0, "operation": 2, "isPassed": passed,
                    "relatedId": "42", "relatedName": f"词条编辑 {record_id}",
                    "applyTime": f"2026-11-{record_id:02}T09:00:00",
                    "passedTime": f"2026-11-{record_id + 1:02}T10:00:00" if passed is not None else None,
                })
                if record_id == 10:
                    result[-1].update(type=7, operation=23, relatedId="9001", relatedName="夏日回响", playedGameEntryId=42)
            sort_key = {"PassedTime": "passedTime", "ApplyTime": "applyTime"}.get(query.get("sortfield"), "id")
            result.sort(key=lambda record: (record[sort_key] is not None, record[sort_key]),
                        reverse=query.get("sortdirection") == "Descending")
            page = int(query["currentpage"])
            size = int(query["maxresultcount"])
            start = (page - 1) * size
            return self.send({"data": result[start:start + size], "totalCount": len(result),
                              "currentPage": page, "maxResultCount": size})
        if path == "/api/comments/getcomments/3/42":
            return self.send({"items": []})
        if path == "/api/expo/getusertask":
            return self.send({})
        if path == "/api/entries/getentryview/42":
            return self.send({
                "id": 42, "name": "图片注释测试", "type": 1,
                "mainPicture": MEDIA, "mainPage": caption_body(),
            })
        if path == "/api/entries/getentryeditrecordpreview/42":
            return self.send({"totalCount": 1, "items": [{
                "id": 20, "operation": 2, "applyTime": "2026-11-12T09:30:00",
                "authorName": "星海编辑", "authorPhoto": MEDIA, "authorRanks": [],
            }]})
        if path == "/api/entries/getentryeditinforbindmodel/42":
            return self.send({"examines": [{
                "id": 20, "type": 0, "operation": 2, "isPassed": True,
                "applyTime": "2026-11-12T09:30:00",
                "userInfor": {"id": "editor-test", "name": "星海编辑"},
            }]})
        if path == "/api/peripheries/getentryoverviewperipheries/42":
            return self.send({"objectId": "42", "name": "图片注释测试", "peripheries": []})
        if "getexaminesoverview/" in path:
            record_id = int(path.rsplit("/", 1)[1])
            if record_id == 404:
                return self.send({}, 404)
            return self.send(overview(record_id))
        if "getexamineview/" in path:
            record_id = int(path.rsplit("/", 1)[1])
            if record_id == 404:
                return self.send({}, 404)
            if record_id in (19, 109):
                time.sleep(.5)
            return self.send(record(record_id))
        if "getcontrasteditrecordviews/" in path:
            before, after = map(int, path.split("/")[-2:])
            if after == 917:
                return self.send({"contrastId": before, "currentId": after,
                                  "contrastModel": {}, "currentModel": {"tags": REVIEW_TAGS}})
            if after == 916:
                defaults = "https://res.cngal.org/_content/CnGalWebSite.Shared/images/default/"
                return self.send({
                    "contrastId": before, "currentId": after,
                    "contrastModel": {"mainPicture": defaults + "app.png", "thumbnail": defaults + "user.png"},
                    "currentModel": {"mainPicture": MEDIA + "?portrait", "thumbnail": MEDIA + "?small",
                                     "backgroundPicture": MEDIA + "?wide"},
                })
            if after == 113 and "retry" not in COUNTS:
                COUNTS["retry"] = 1
                time.sleep(.6)
                return self.send({}, 400)
            return self.send({
                "contrastId": before,
                "currentId": after,
                "contrastModel": entry_model(before),
                "currentModel": entry_model(after),
            })
        return self.send([])

    def do_POST(self):
        path = urlparse(self.path).path.lower()
        if self.headers.get("Transfer-Encoding", "").lower() == "chunked":
            chunks = []
            while True:
                size = int(self.rfile.readline().strip().split(b";", 1)[0], 16)
                if size == 0:
                    self.rfile.readline()
                    break
                chunks.append(self.rfile.read(size))
                self.rfile.read(2)
            body = b"".join(chunks)
        else:
            body = self.rfile.read(int(self.headers.get("Content-Length", "0")))
        data = {k.lower(): v for k, v in json.loads(body or "{}").items()}
        if path == "/__reset":
            STATE.clear()
            COUNTS.clear()
            SECTION_WRITES.clear()
            return self.send({"fixture": "cngal-examine-local"})
        if path == "/api/entries/submitgamewithroles":
            SECTION_WRITES.append(dict(path=path, body=data))
            return self.send({"successful": True, "gameId": 42, "roleIds": [43, 44]})
        if path == "/api/entries/establishentry":
            SECTION_WRITES.append(dict(path=path, body=data))
            return self.send({"successful": True, "error": "42"})
        if path.startswith("/api/entries/edit"):
            SECTION_WRITES.append(dict(path=path, version=self.headers.get("If-Match"), body=data))
            return self.send({"successful": True, "outcome": "Pending" if path.endswith("/editmain") else "Unchanged"})
        if path == "/api/examines/proc":
            record_id = data["id"]
            COUNTS[record_id] = COUNTS.get(record_id, 0) + 1
            if record_id == 107 and COUNTS[record_id] == 1:
                return self.send({"successful": False, "error": "模拟网络失败，请重试。"})
            if record_id == 108:
                STATE[record_id] = {"isPassed": True, "comments": "已由其他审核员处理。"}
                return self.send({"successful": False, "error": "该记录已被处理。"})
            STATE[record_id] = {"isPassed": data["ispassed"], "comments": data.get("comments", "")}
            return self.send({"successful": True})
        return self.send({})


if __name__ == "__main__":
    print(f"CnGal examine fixture: http://127.0.0.1:{PORT}", flush=True)
    ThreadingHTTPServer(("127.0.0.1", PORT), Handler).serve_forever()
