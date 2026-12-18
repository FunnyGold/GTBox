# GTBox Ren'Py 回归夹具（自制，非任何游戏内容）
# 覆盖：options 里的 define 字符串、screens 里的界面文案

define config.name = "GTBox RenPy Fixture"
define config.version = "1.0"

init python:
    def gtbox_fixture_helper(text):
        return text

screen main_menu():
    tag menu
    frame:
        vbox:
            textbutton "ゲームを始める" action Start()
            textbutton "設定" action ShowMenu("preferences")
            textbutton "終了" action Quit(confirm=False)

screen preferences():
    tag menu
    vbox:
        text "音量"
        bar value Preference("text speed")
        textbutton "戻る" action Return()
