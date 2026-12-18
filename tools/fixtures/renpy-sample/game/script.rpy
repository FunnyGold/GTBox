# GTBox Ren'Py 回归夹具（自制，非任何游戏内容）
# 覆盖：对白、带说话人、菜单选项、translate 块（应被跳过）、define 字符串、多行/转义

define config.name = "GTBox RenPy Fixture"
define gui.accent_color = "#4a90d9"

label start:
    scene bg room
    show eileen happy

    "ここは小さな村の入り口です。"
    e "こんにちは、旅の人。"
    n "『ようこそ』と書かれた看板がある。"

    menu:
        "村に入る":
            jump village
        "引き返す":
            jump leave

label village:
    "村の中は静かだった。"
    e "気をつけてね、夜は危ないから。"
    $ print("この行はコードなので抽出されないはず")
    return

label leave:
    "旅人は来た道を戻った。"
    return

translate japanese strings:
    old "Start"
    new "スタート"
